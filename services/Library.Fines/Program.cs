using Library.Common;
using Library.Fines;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

var app = ServiceHost.Build<FinesDb>(args, "fines");
var fines = app.MapGroup("/api/fines").RequireAuthorization().WithTags("Fines");

fines.MapGet("/", async (Guid? readerId, ClaimsPrincipal user, FinesDb db, CancellationToken ct) =>
{
    var owner = readerId ?? user.Subject();
    user.RequireOwner(owner);
    return TypedResults.Ok(await db.Fines.Where(fine => fine.ReaderId == owner)
        .OrderByDescending(fine => fine.CreatedAt).ToListAsync(ct));
});

fines.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, FinesDb db, CancellationToken ct) =>
{
    var fine = await Find(db, id, ct);
    user.RequireOwner(fine.ReaderId);
    return TypedResults.Ok(fine);
});

fines.MapPost("/{id:guid}/cancel", async (Guid id, CancelFine form, FinesDb db, TimeProvider clock, CancellationToken ct) =>
{
    var reason = Access.Text(form.Reason, 300, "Reason");
    await using var transaction = await db.Write(ct);
    var fine = await Find(db, id, ct);
    if (fine.Status == FineStatus.Cancelled)
        return TypedResults.Ok(fine);
    if (fine.Status != FineStatus.Outstanding)
        throw ApiError.Conflict("Only outstanding fines may be cancelled.");
    fine.Status = FineStatus.Cancelled;
    fine.ClosedAt = clock.GetUtcNow().UtcDateTime;
    fine.CancelReason = reason;
    await db.Commit(transaction, ct);
    return TypedResults.Ok(fine);
}).RequireAuthorization("Staff");

fines.MapGet("/rules", async (FinesDb db, CancellationToken ct) =>
    TypedResults.Ok(await Rules(db, ct))).RequireAuthorization("Staff");

fines.MapPut("/rules", async (RulesForm form, FinesDb db, CancellationToken ct) =>
{
    if (form.DailyMinor is not (>= 1 and <= 100_000) || form.LostMinor is not (>= 1 and <= 10_000_000) ||
        form.MaxMinor is not (>= 1 and <= 10_000_000) || form.MaxMinor < form.LostMinor || form.MaxMinor < form.DailyMinor)
        throw ApiError.Bad("Specify positive rates and a maximum at least as large as both rates.");
    await using var transaction = await db.Write(ct);
    var rules = await db.Rules.FindAsync([1], ct);
    if (rules is null)
    {
        rules = new FineRules();
        db.Rules.Add(rules);
    }
    rules.DailyMinor = form.DailyMinor.Value;
    rules.LostMinor = form.LostMinor.Value;
    rules.MaxMinor = form.MaxMinor.Value;
    await db.Commit(transaction, ct);
    return TypedResults.Ok(rules);
}).RequireAuthorization("Staff");

var internalApi = app.MapGroup("/internal/fines").RequireAuthorization("Internal").ExcludeFromDescription();

internalApi.MapGet("/{id:guid}/quote", async (Guid id, FinesDb db, CancellationToken ct) =>
{
    var fine = await Find(db, id, ct);
    return TypedResults.Ok(new FineQuote(fine.Id, fine.ReaderId, fine.AmountMinor, fine.Currency,
        fine.Status == FineStatus.Outstanding));
});

internalApi.MapPost("/loan-charges", async (LoanCharge charge, FinesDb db, TimeProvider clock, CancellationToken ct) =>
{
    Access.Ids(charge.LoanId, charge.ReaderId);
    if (charge.LateDays < 0 || (charge.LateDays == 0 && !charge.Lost))
        throw ApiError.Bad("The loan charge requires a delay or a loss.");

    await using var transaction = await db.Write(ct);
    if (!await db.Accept(charge.EventId, ct))
        return TypedResults.NoContent();
    if (!await db.Fines.AnyAsync(fine => fine.LoanId == charge.LoanId, ct))
    {
        var rules = await Rules(db, ct);
        var amount = Math.Min(rules.MaxMinor, (long)charge.LateDays * rules.DailyMinor + (charge.Lost ? rules.LostMinor : 0));
        var now = clock.GetUtcNow().UtcDateTime;
        var fine = new Fine
        {
            Id = Guid.NewGuid(), LoanId = charge.LoanId, ReaderId = charge.ReaderId, AmountMinor = (int)amount,
            LateDays = charge.LateDays, Lost = charge.Lost, CreatedAt = now
        };
        db.Fines.Add(fine);
        db.Notify(fine.ReaderId, NotificationKind.FineCharged,
            $"Fine {fine.Id} was charged: {fine.AmountMinor / 100m:F2} {fine.Currency}.", now);
    }
    await db.Commit(transaction, ct);
    return TypedResults.NoContent();
});

internalApi.MapPost("/settlements", async (SettleFine payment, FinesDb db, TimeProvider clock, CancellationToken ct) =>
{
    await using var transaction = await db.Write(ct);
    if (!await db.Accept(payment.PaymentId, ct))
        return TypedResults.NoContent();
    var fine = await db.Fines.FindAsync([payment.FineId], ct);
    var now = clock.GetUtcNow().UtcDateTime;
    var accepted = fine is { Status: FineStatus.Outstanding } && fine.ReaderId == payment.ReaderId &&
        fine.AmountMinor == payment.AmountMinor && fine.Currency == payment.Currency;
    if (accepted)
    {
        fine!.Status = FineStatus.Paid;
        fine.ClosedAt = now;
        fine.PaymentId = payment.PaymentId;
    }
    db.Send("Payments", "/internal/payments/settlements",
        new PaymentSettlement(payment.PaymentId, payment.FineId, accepted), now);
    await db.Commit(transaction, ct);
    return TypedResults.NoContent();
});

app.Run();

static async Task<Fine> Find(FinesDb db, Guid id, CancellationToken ct) =>
    await db.Fines.FindAsync([id], ct) ?? throw ApiError.Missing("Fine");

static async Task<FineRules> Rules(FinesDb db, CancellationToken ct) =>
    await db.Rules.FindAsync([1], ct) ?? new FineRules();
