using Library.Common;
using Library.Payments;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

var app = ServiceHost.Build<PaymentsDb>(args, "payments");
var payments = app.MapGroup("/api/payments").RequireAuthorization().WithTags("Payments");

payments.MapPost("/", async (PaymentForm form, ClaimsPrincipal user, PaymentsDb db,
    ServiceClient client, TimeProvider clock, CancellationToken ct) =>
{
    Access.Ids(form.Id, form.FineId);
    await using var transaction = await db.Write(ct);
    var prior = await db.Payments.FindAsync([form.Id], ct);
    if (prior is not null)
    {
        user.RequireOwner(prior.ReaderId);
        if (prior.FineId != form.FineId)
            throw ApiError.Conflict("The payment ID was already used for another fine.");
        return TypedResults.Ok(prior);
    }

    var quote = await client.Get<FineQuote>("Fines", $"/internal/fines/{form.FineId}/quote", ct)
        ?? throw ApiError.Missing("Fine");
    user.RequireOwner(quote.ReaderId);
    if (!quote.Payable || await db.Payments.AnyAsync(payment => payment.FineId == form.FineId &&
        payment.Status != PaymentStatus.Failed, ct))
        throw ApiError.Conflict("This fine cannot accept a new payment.");

    var payment = new Payment
    {
        Id = form.Id, FineId = quote.Id, ReaderId = quote.ReaderId, AmountMinor = quote.AmountMinor,
        Currency = quote.Currency, CreatedAt = clock.GetUtcNow().UtcDateTime
    };
    db.Payments.Add(payment);
    await db.Commit(transaction, ct);
    return TypedResults.Ok(payment);
}).WithSummary("Create a payment attempt using the amount from Fines");

payments.MapGet("/", async (Guid? readerId, ClaimsPrincipal user, PaymentsDb db, CancellationToken ct) =>
{
    var owner = readerId ?? user.Subject();
    user.RequireOwner(owner);
    return TypedResults.Ok(await db.Payments.Where(payment => payment.ReaderId == owner)
        .OrderByDescending(payment => payment.CreatedAt).ToListAsync(ct));
});

payments.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, PaymentsDb db, CancellationToken ct) =>
{
    var payment = await Find(db, id, ct);
    user.RequireOwner(payment.ReaderId);
    return TypedResults.Ok(payment);
});

payments.MapPut("/{id:guid}/result", async (Guid id, PaymentResult form, PaymentsDb db, TimeProvider clock, CancellationToken ct) =>
{
    if (form.Approved is null)
        throw ApiError.Bad("Specify approved as true or false.");
    await using var transaction = await db.Write(ct);
    var payment = await Find(db, id, ct);
    if (payment.Approved == form.Approved)
        return TypedResults.Ok(payment);
    if (payment.Status != PaymentStatus.Pending)
        throw ApiError.Conflict("The result of this payment attempt was already recorded.");

    var now = clock.GetUtcNow().UtcDateTime;
    payment.Approved = form.Approved;
    if (form.Approved.Value)
    {
        payment.Status = PaymentStatus.Processing;
        db.Send("Fines", "/internal/fines/settlements",
            new SettleFine(id, payment.FineId, payment.ReaderId, payment.AmountMinor, payment.Currency), now);
    }
    else
    {
        Finish(db, payment, false, "Payment was declined.", now);
    }
    await db.Commit(transaction, ct);
    return TypedResults.Ok(payment);
}).RequireAuthorization("Staff").WithSummary("Record the result of the simulated payment provider");

app.MapPost("/internal/payments/settlements", async (PaymentSettlement message, PaymentsDb db,
    TimeProvider clock, CancellationToken ct) =>
{
    await using var transaction = await db.Write(ct);
    var payment = await Find(db, message.PaymentId, ct);
    if (payment.FineId != message.FineId || payment.Approved != true)
        throw ApiError.Conflict("The settlement does not match this payment.");
    if (payment.Status == PaymentStatus.Processing)
    {
        Finish(db, payment, message.Accepted, "The fine could not be settled.", clock.GetUtcNow().UtcDateTime);
        await db.Commit(transaction, ct);
    }
    return TypedResults.NoContent();
}).RequireAuthorization("Internal").ExcludeFromDescription();

app.Run();

static async Task<Payment> Find(PaymentsDb db, Guid id, CancellationToken ct) =>
    await db.Payments.FindAsync([id], ct) ?? throw ApiError.Missing("Payment");

static void Finish(PaymentsDb db, Payment payment, bool success, string failure, DateTime now)
{
    payment.Status = success ? PaymentStatus.Succeeded : PaymentStatus.Failed;
    payment.FailureReason = success ? null : failure;
    payment.CompletedAt = now;
    db.Notify(payment.ReaderId, success ? NotificationKind.PaymentSucceeded : NotificationKind.PaymentFailed,
        success ? $"Payment {payment.Id} succeeded." : $"Payment {payment.Id} failed. {failure}", now);
}
