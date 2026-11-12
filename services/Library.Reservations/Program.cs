using Library.Common;
using Library.Reservations;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

var app = ServiceHost.Build<ReservationsDb>(args, "reservations", services =>
{
    services.AddSingleton<InventoryClient>();
    services.AddScoped<ReservationQueue>();
    services.AddHostedService<RecurringWorker<ReservationQueue>>();
});
var reservations = app.MapGroup("/api/reservations").RequireAuthorization().WithTags("Reservations");

reservations.MapPost("/", async (ReserveForm form, ClaimsPrincipal user, ReservationsDb db, ServiceClient client,
    InventoryClient inventory, TimeProvider clock, CancellationToken ct) =>
{
    Access.Ids(form.Id, form.BookId);
    var readerId = user.Subject();
    await using var transaction = await db.Write(ct);
    var prior = await db.Reservations.FindAsync([form.Id], ct);
    if (prior is not null)
    {
        if (prior.ReaderId != readerId || prior.BookId != form.BookId)
            throw ApiError.Conflict("The reservation ID was already used with other details.");
        return TypedResults.Ok(prior);
    }
    var now = clock.GetUtcNow().UtcDateTime;
    if (await db.Active(now).AnyAsync(item => item.BookId == form.BookId && item.ReaderId == readerId, ct))
        throw ApiError.Conflict("You already have an active reservation for this book.");

    await inventory.VerifyBook(form.BookId, ct);
    var eligibility = await client.Get<ReaderEligibility>("Readers", $"/internal/readers/{readerId}/eligibility", ct);
    if (eligibility is null)
        throw ApiError.Missing("Reader");
    if (!eligibility.Active || eligibility.LoanLimit == 0)
        throw ApiError.Conflict("This reader cannot borrow books.");

    var order = await db.Reservations.MaxAsync(item => (long?)item.QueueNumber, ct) ?? 0;
    var reservation = new Reservation
    {
        Id = form.Id, ReaderId = readerId, BookId = form.BookId, CreatedAt = now, QueueNumber = order + 1
    };
    db.Reservations.Add(reservation);
    await db.Commit(transaction, ct);
    return TypedResults.Ok(reservation);
}).WithSummary("Join the queue for a book");

reservations.MapGet("/", async (Guid? readerId, ClaimsPrincipal user, ReservationsDb db, CancellationToken ct) =>
{
    var owner = readerId ?? user.Subject();
    user.RequireOwner(owner);
    return TypedResults.Ok(await db.Reservations.Where(item => item.ReaderId == owner)
        .OrderByDescending(item => item.QueueNumber).ToListAsync(ct));
});

reservations.MapGet("/books/{bookId:guid}/queue", async (Guid bookId, ReservationsDb db, TimeProvider clock, CancellationToken ct) =>
    TypedResults.Ok(await db.Active(clock.GetUtcNow().UtcDateTime).Where(item => item.BookId == bookId)
        .OrderBy(item => item.QueueNumber).ToListAsync(ct))).RequireAuthorization("Staff");

reservations.MapGet("/active", async (ReservationsDb db, TimeProvider clock, CancellationToken ct) =>
    TypedResults.Ok(await db.Active(clock.GetUtcNow().UtcDateTime)
        .OrderBy(item => item.QueueNumber).ToListAsync(ct)))
    .RequireAuthorization("Staff")
    .WithSummary("List active reservations across readers");

reservations.MapPost("/{id:guid}/cancel", async (Guid id, ClaimsPrincipal user, ReservationsDb db,
    ReservationQueue queue, InventoryClient inventory, TimeProvider clock, CancellationToken ct) =>
{
    await using var transaction = await db.Write(ct);
    var item = await db.Reservations.FindAsync([id], ct) ?? throw ApiError.Missing("Reservation");
    user.RequireOwner(item.ReaderId);
    if (item.Status == ReservationStatus.Cancelled)
        return TypedResults.Ok(item);
    if (item.Status is ReservationStatus.Collected or ReservationStatus.Expired)
        throw ApiError.Conflict("This reservation is already closed.");

    if (item.CopyId is Guid heldCopy)
        await inventory.Change(heldCopy, item.Id, "release", ct);
    item.Status = ReservationStatus.Cancelled;
    await db.SaveChangesAsync(ct);
    if (item.CopyId is Guid copyId)
        await queue.Assign(item.BookId, copyId, clock.GetUtcNow().UtcDateTime, ct);

    await db.Commit(transaction, ct);
    return TypedResults.Ok(item);
});

reservations.MapPost("/books/{bookId:guid}/offer", async (Guid bookId, OfferForm form, ReservationsDb db,
    ReservationQueue queue, ServiceClient client, InventoryClient inventory, TimeProvider clock, CancellationToken ct) =>
{
    Access.Ids(bookId, form.CopyId);
    await inventory.VerifyCopy(bookId, form.CopyId, ct);
    await using var transaction = await db.Write(ct);
    var status = await client.Get<CopyStatus>("Loans", $"/internal/loans/copies/{form.CopyId}/status", ct);
    if (status?.Available != true)
        throw ApiError.Conflict("The copy is on loan, lost, or being released.");
    var assigned = await queue.Assign(bookId, form.CopyId, clock.GetUtcNow().UtcDateTime, ct);
    await db.Commit(transaction, ct);
    return TypedResults.Ok(new OfferResult(assigned));
}).RequireAuthorization("Staff").WithSummary("Offer a free copy to the first reader in the queue");

var internalApi = app.MapGroup("/internal/reservations").RequireAuthorization("Internal").ExcludeFromDescription();

internalApi.MapGet("/books/{bookId:guid}/checkout", async (Guid bookId, Guid readerId, Guid copyId,
    ReservationsDb db, TimeProvider clock, CancellationToken ct) =>
{
    var active = db.Active(clock.GetUtcNow().UtcDateTime).Where(item => item.BookId == bookId);
    var hold = await active.FirstOrDefaultAsync(item => item.CopyId == copyId && item.Status == ReservationStatus.Ready, ct);
    if (hold is not null)
    {
        return TypedResults.Ok(hold.ReaderId == readerId
            ? new CheckoutAccess(true, hold.Id)
            : new CheckoutAccess(false, null));
    }

    var hasQueue = await active.AnyAsync(item => item.Status == ReservationStatus.Waiting || item.ReaderId == readerId, ct);
    return TypedResults.Ok(new CheckoutAccess(!hasQueue, null));
});

internalApi.MapGet("/books/{bookId:guid}/waiting", async (Guid bookId, Guid excludeReaderId, ReservationsDb db,
    TimeProvider clock, CancellationToken ct) =>
    TypedResults.Ok(new QueueStatus(await db.Active(clock.GetUtcNow().UtcDateTime)
        .AnyAsync(item => item.BookId == bookId && item.ReaderId != excludeReaderId, ct))));

internalApi.MapPost("/copies/released", async (CopyReleased message, ReservationsDb db, ReservationQueue queue,
    TimeProvider clock, CancellationToken ct) =>
{
    Access.Ids(message.BookId, message.CopyId);
    await using var transaction = await db.Write(ct);
    if (await db.Accept(message.EventId, ct))
    {
        await queue.Assign(message.BookId, message.CopyId, clock.GetUtcNow().UtcDateTime, ct);
        await db.Commit(transaction, ct);
    }
    return TypedResults.NoContent();
});

internalApi.MapPost("/collected", async (ReservationCollected message, ReservationsDb db, CancellationToken ct) =>
{
    await using var transaction = await db.Write(ct);
    if (await db.Accept(message.EventId, ct))
    {
        var item = await db.Reservations.FindAsync([message.ReservationId], ct) ?? throw ApiError.Missing("Reservation");
        if (item.CopyId != message.CopyId || item.ReaderId != message.ReaderId)
            throw ApiError.Conflict("The checkout does not match the reservation.");
        item.Status = ReservationStatus.Collected;

        // Expiry or cancellation may have reassigned this copy while the checkout was in flight.
        var replacement = await db.Reservations.FirstOrDefaultAsync(other =>
            other.Id != item.Id && other.CopyId == message.CopyId && other.Status == ReservationStatus.Ready, ct);
        if (replacement is not null)
        {
            replacement.Status = ReservationStatus.Waiting;
            replacement.CopyId = null;
            replacement.PickupBy = null;
        }
        await db.Commit(transaction, ct);
    }
    return TypedResults.NoContent();
});

app.Run();

