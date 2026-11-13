using Library.Payments.Api.Contracts;
using Library.Payments.Api.Models.Responses;

namespace Library.Payments.Api.Services.Interface;

// Контракт бизнес-операций платежей для контроллера.
public interface IPaymentService
{
    Task<(PaymentResponse Payment, bool Created)> CreateAsync(CreatePaymentRequest request, CancellationToken ct);
    Task<PaymentResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<PagedResponse<PaymentResponse>> GetListAsync(GetPaymentsRequest request, CancellationToken ct);
    Task<PaymentResponse?> RejectAsync(Guid id, CancellationToken ct);
    Task<PaymentResponse?> ConfirmAsync( Guid id, CancellationToken ct);
}
