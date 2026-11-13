using System.ComponentModel.DataAnnotations;
using Library.Payments.Api.Clients;
using Library.Payments.Api.Contracts;
using Library.Payments.Api.Data;
using Library.Payments.Api.Infrastructure;
using Library.Payments.Api.Models.DbModels;
using Library.Payments.Api.Models.Responses;
using Library.Payments.Api.Services.Interface;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Library.Payments.Api.Services;

public class PaymentService(PaymentsDbContext db, FinesClient fines,
    ILogger<PaymentService> logger) : IPaymentService
{
    public async Task<(PaymentResponse Payment, bool Created)> CreateAsync(CreatePaymentRequest request, CancellationToken ct)
    {
        if (request.FineId == Guid.Empty || request.IdempotencyKey == Guid.Empty)
            throw new ApiException(400, "Укажите FineId и IdempotencyKey.");

        if (request.Method is not ("Online" or "Cash")) throw new ApiException(400, "Выберите способ оплаты.");
        var existing = await db.Payments.AsNoTracking()
            .SingleOrDefaultAsync(x => x.IdempotencyKey == request.IdempotencyKey, ct);
        if (existing is not null) return (Replay(existing, request), false);

        if (await db.Payments.AnyAsync(x => x.FineId == request.FineId && x.Status != "Rejected", ct))
            throw new ApiException(409, "Для штрафа уже зарегистрирована платёжная заявка.");

        var fine = await fines.GetAsync(request.FineId, ct);
        if (fine.Status != "Unpaid")
            throw new ApiException(409, "Заявку можно создать только для неоплаченного штрафа.");

        var payment = new Payment
        {
            IdempotencyKey = request.IdempotencyKey,
            FineId = fine.Id,
            ReaderId = fine.ReaderId,
            Method = request.Method,
            Amount = fine.Amount
        };
        db.Payments.Add(payment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
            (pg.ConstraintName == "IX_payments_IdempotencyKey" || pg.ConstraintName == "IX_payments_FineId"))
        {
            db.Entry(payment).State = EntityState.Detached;
            existing = await db.Payments.AsNoTracking()
                .SingleOrDefaultAsync(x => x.IdempotencyKey == request.IdempotencyKey, ct);
            if (existing is not null) return (Replay(existing, request), false);
            throw new ApiException(409, "Для штрафа уже зарегистрирована платёжная заявка.");
        }
        logger.LogInformation("Зарегистрирована заявка {PaymentId} для штрафа {FineId}", payment.Id, payment.FineId);
        return (Map(payment), true);
    }

    public async Task<PaymentResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return payment is null ? null : Map(payment);
    }

    public async Task<PagedResponse<PaymentResponse>> GetListAsync(GetPaymentsRequest request, CancellationToken ct)
    {
        Validator.ValidateObject(request, new ValidationContext(request), true);
        var query = db.Payments.AsNoTracking();
        if (request.ReaderId.HasValue) query = query.Where(x => x.ReaderId == request.ReaderId);
        if (request.FineId.HasValue) query = query.Where(x => x.FineId == request.FineId);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(ct);
        return new(rows.Select(Map).ToList(), count, request.Page, request.PageSize);
    }

    public async Task<PaymentResponse?> RejectAsync(Guid id, CancellationToken ct)
    {
        await db.Payments.Where(x => x.Id == id && x.Status == "PendingSettlement")
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Rejected"), ct);
        var result = await GetAsync(id, ct);
        if (result != null && result.Status != "Rejected") throw new ApiException(409, "Решение уже принято.");
        return result;
    }

    private static PaymentResponse Replay(Payment payment, CreatePaymentRequest request)
    {
        if (payment.FineId != request.FineId || payment.Method != request.Method)
            throw new ApiException(409, "Этот ключ повтора уже использован для другого штрафа.");
        return Map(payment);
    }

    private static PaymentResponse Map(Payment p) =>
        new(p.Id, p.FineId, p.ReaderId, p.Amount, p.Status, p.CreatedAtUtc, p.Method);

    public async Task<PaymentResponse?> ConfirmAsync(
    Guid id,
    CancellationToken ct)
    {
        var payment = await db.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, ct);

        if (payment is null)
        {
            return null;
        }

        if (payment.Status == "Succeeded")
        {
            return Map(payment);
        }

        if (payment.Status == "Rejected")
        {
            throw new ApiException(
                409,
                "Платёжная заявка отклонена.");
        }

        if (payment.Status is not ("PendingSettlement" or "Confirming"))
        {
            throw new ApiException(
                409,
                "Текущее состояние заявки не допускает подтверждение.");
        }

        if (payment.Status == "PendingSettlement")
        {
            var claimed = await db.Payments.Where(x => x.Id == id && x.Status == "PendingSettlement")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Confirming"), ct);
            if (claimed == 0) return await ConfirmAsync(id, ct);
        }
        var settled = await fines.SettleAsync(
            payment.FineId,
            payment.Id,
            payment.Amount,
            ct);

        if (!settled)
        {
            await db.Payments
                .Where(x =>
                    x.Id == id &&
                    x.Status == "Confirming")
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, "Rejected"),
                    ct);

            throw new ApiException(
                409,
                "Штраф отменён, оплачен другим платежом или сумма не совпадает.");
        }

        await db.Payments
            .Where(x =>
                x.Id == id &&
                x.Status == "Confirming")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, "Succeeded"),
                ct);

        var result = await db.Payments
            .AsNoTracking()
            .SingleAsync(x => x.Id == id, ct);

        if (result.Status != "Succeeded")
        {
            throw new ApiException(
                409,
                "Состояние платежа не позволяет завершить подтверждение.");
        }

        logger.LogInformation(
            "Подтверждена учебная оплата {PaymentId} штрафа {FineId}",
            result.Id,
            result.FineId);

        return Map(result);
    }
}
