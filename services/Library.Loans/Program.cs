using Library.Common;
using Library.Loans;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

var app = ServiceHost.Build<LoansDb>(args, "loans", services =>
{
    services.AddSingleton<InventoryClient>();
    services.AddScoped<ReminderJob>();
    services.AddHostedService<RecurringWorker<ReminderJob>>();
});
var loans = app.MapGroup("/api/loans").RequireAuthorization().WithTags("Loans");

loans.MapPost("/", async (IssueForm form, LoansDb db, ServiceClient client, InventoryClient inventory,
    IConfiguration config, TimeProvider clock, CancellationToken ct) =>
{
    Access.Ids(form.Id, form.ReaderId, form.BookId, form.CopyId);
    await using var transaction = await db.Write(ct);
    var existing = await db.Loans.FindAsync([form.Id], ct);
    if (existing is not null)
    {
        if (existing.ReaderId != form.ReaderId || existing.BookId != form.BookId || existing.CopyId != form.CopyId)
            throw ApiError.Conflict("The loan ID was already used with other details.");
        return TypedResults.Ok(existing);
    }

    if (!await CopyIsFree(db, form.CopyId, ct))
        throw ApiError.Conflict("The copy is on loan, lost, or being released.");

    await inventory.VerifyCopy(form.BookId, form.CopyId, ct);
    var eligibility = await client.Get<ReaderEligibility>("Readers", $"/internal/readers/{form.ReaderId}/eligibility", ct)
        ?? throw ApiError.Missing("Reader");
    var activeLoans = await db.Loans.CountAsync(loan => loan.ReaderId == form.ReaderId && loan.Status == LoanStatus.Active, ct);
    if (!eligibility.Active || activeLoans >= eligibility.LoanLimit)
        throw ApiError.Conflict("Reader is blocked or has reached the loan limit.");

    var checkout = await client.Get<CheckoutAccess>("Reservations",
        $"/internal/reservations/books/{form.BookId}/checkout?readerId={form.ReaderId}&copyId={form.CopyId}", ct);
    if (checkout?.Allowed != true)
        throw ApiError.Conflict("This copy is reserved or the waiting queue must be served first.");
    if (checkout.ReservationId is Guid reservationId &&
        await db.Loans.AnyAsync(loan => loan.ReservationId == reservationId, ct))
        throw ApiError.Conflict("The reservation has already been collected.");

    var now = clock.GetUtcNow().UtcDateTime;
    var loan = new Loan
    {
        Id = form.Id, ReaderId = form.ReaderId, BookId = form.BookId, CopyId = form.CopyId,
        IssuedAt = now, DueAt = now + LoanTiming.Duration(config), ReservationId = checkout.ReservationId
    };
    await inventory.Change(form.CopyId, loan.Id, "checkout", ct, loan.ReservationId);
    db.Loans.Add(loan);
    db.Notify(loan.ReaderId, NotificationKind.LoanIssued,
        $"Вам выдана книга. Срок возврата — {loan.DueAt:dd.MM.yyyy HH:mm} UTC.", now);
    if (checkout.ReservationId is Guid collected)
    {
        loan.CollectionMessageId = db.Send("Reservations", "/internal/reservations/collected",
            new ReservationCollected(Guid.NewGuid(), collected, form.CopyId, form.ReaderId), now);
    }

    await db.Commit(transaction, ct);
    return TypedResults.Ok(loan);
}).RequireAuthorization("Staff").WithSummary("Issue a physical copy to a reader");

loans.MapGet("/", async (Guid? readerId, ClaimsPrincipal user, LoansDb db, CancellationToken ct) =>
{
    var owner = readerId ?? user.Subject();
    user.RequireOwner(owner);
    return TypedResults.Ok(await db.Loans.Where(loan => loan.ReaderId == owner)
        .OrderByDescending(loan => loan.IssuedAt).ToListAsync(ct));
}).WithSummary("Read a reader's loan history");

loans.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, LoansDb db, CancellationToken ct) =>
{
    var loan = await Find(db, id, ct);
    user.RequireOwner(loan.ReaderId);
    return TypedResults.Ok(loan);
});

loans.MapPost("/{id:guid}/renew", async (Guid id, RenewForm form, ClaimsPrincipal user, LoansDb db,
    ServiceClient client, IConfiguration config, TimeProvider clock, CancellationToken ct) =>
{
    Access.Ids(form.RequestId);
    await using var transaction = await db.Write(ct);
    var loan = await Find(db, id, ct);
    user.RequireOwner(loan.ReaderId);
    var prior = await db.Renewals.FindAsync([form.RequestId], ct);
    if (prior is not null)
    {
        if (prior.LoanId != id)
            throw ApiError.Conflict("The renewal ID was already used for another loan.");
        return TypedResults.Ok(loan);
    }

    var now = clock.GetUtcNow().UtcDateTime;
    if (loan.Status != LoanStatus.Active || loan.DueAt <= now ||
        loan.RenewalCount >= Math.Clamp(config.GetValue("Loans:MaxRenewals", 2), 0, 10))
        throw ApiError.Conflict("The loan cannot be renewed.");

    var eligibility = await client.Get<ReaderEligibility>("Readers", $"/internal/readers/{loan.ReaderId}/eligibility", ct);
    if (eligibility?.Active != true)
        throw ApiError.Conflict("Reader is blocked or missing.");
    var queue = await client.Get<QueueStatus>("Reservations",
        $"/internal/reservations/books/{loan.BookId}/waiting?excludeReaderId={loan.ReaderId}", ct);
    if (queue is null || queue.Waiting)
        throw ApiError.Conflict("Another reader is waiting for this book.");

    db.Renewals.Add(new Renewal { Id = form.RequestId, LoanId = id });
    loan.DueAt += LoanTiming.Duration(config);
    loan.RenewalCount++;
    await db.Commit(transaction, ct);
    return TypedResults.Ok(loan);
});

loans.MapPost("/{id:guid}/return", async (Guid id, LoansDb db, TimeProvider clock, CancellationToken ct) =>
    TypedResults.Ok(await Close(db, id, LoanStatus.Returned, clock, ct))).RequireAuthorization("Staff");

loans.MapPost("/{id:guid}/lost", async (Guid id, LoansDb db, TimeProvider clock, CancellationToken ct) =>
    TypedResults.Ok(await Close(db, id, LoanStatus.Lost, clock, ct))).RequireAuthorization("Staff");

app.MapGet("/internal/loans/copies/{id:guid}/status", async (Guid id, LoansDb db, CancellationToken ct) =>
    TypedResults.Ok(new CopyStatus(await CopyIsFree(db, id, ct))))
    .RequireAuthorization("Internal").ExcludeFromDescription();

app.MapGet("/internal/loans/readers/{id:guid}/history", async (Guid id, LoansDb db, CancellationToken ct) =>
    TypedResults.Ok(await db.Loans.Where(x=>x.ReaderId==id).Select(x=>x.BookId).Distinct().ToListAsync(ct)))
    .RequireAuthorization("Internal").ExcludeFromDescription();
app.Run();

static async Task<Loan> Find(LoansDb db, Guid id, CancellationToken ct) =>
    await db.Loans.FindAsync([id], ct) ?? throw ApiError.Missing("Loan");

static async Task<bool> CopyIsFree(LoansDb db, Guid copyId, CancellationToken ct) =>
    !await db.Loans.AnyAsync(loan => loan.CopyId == copyId &&
        (loan.Status != LoanStatus.Returned ||
         db.Outbox.Any(message => message.Id == loan.ReleaseMessageId && message.DeliveredAt == null)), ct);

static async Task<Loan> Close(LoansDb db, Guid id, LoanStatus status, TimeProvider clock, CancellationToken ct)
{
    await using var transaction = await db.Write(ct);
    var loan = await Find(db, id, ct);
    if (loan.Status == status)
        return loan;
    if (loan.Status != LoanStatus.Active)
        throw ApiError.Conflict("The loan is already closed.");

    var now = clock.GetUtcNow().UtcDateTime;
    loan.Status = status;
    loan.ClosedAt = now;
    var lateDays = Math.Max(0, (int)Math.Ceiling((now - loan.DueAt).TotalDays));
    if (lateDays > 0 || status == LoanStatus.Lost)
    {
        db.Send("Fines", "/internal/fines/loan-charges",
            new LoanCharge(Guid.NewGuid(), id, loan.ReaderId, lateDays, status == LoanStatus.Lost), now);
    }
    var inventoryMessage = db.Send("Inventory", $"/api/copies/{loan.CopyId}/state",
        new { operationId = loan.Id, action = status == LoanStatus.Returned ? "return" : "lost" }, now);
    if (status == LoanStatus.Returned)
    {
        loan.ReleaseMessageId = db.Send("Reservations", "/internal/reservations/copies/released",
            new CopyReleased(Guid.NewGuid(), loan.BookId, loan.CopyId), now, inventoryMessage);
    }

    await db.Commit(transaction, ct);
    return loan;
}


