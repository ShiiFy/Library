using Library.Payments.Api.Contracts;
using Library.Payments.Api.Models.Responses;
using Library.Payments.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;

namespace Library.Payments.Api.Controllers;

[ApiController]
[Route("api/payments")]
public class PaymentsController(IPaymentService service) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<PaymentResponse>> Create(CreatePaymentRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(request, ct);
        return result.Created
            ? CreatedAtAction(nameof(GetById), new { id = result.Payment.Id }, result.Payment)
            : Ok(result.Payment);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PaymentResponse>> GetById(Guid id, CancellationToken ct)
    {
        var payment = await service.GetAsync(id, ct);
        if (payment is null) return Problem(statusCode: 404, title: "Платёж не найден.");
        return Ok(payment);
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<PaymentResponse>>> GetList(
        [FromQuery] GetPaymentsRequest request, CancellationToken ct) => Ok(await service.GetListAsync(request, ct));

    [HttpPost("{id:guid}/reject")]
    public async Task<ActionResult<PaymentResponse>> Reject(Guid id, CancellationToken ct)
    {
        var payment = await service.RejectAsync(id, ct);
        return payment == null ? NotFound() : Ok(payment);
    }

    [HttpPost("{id:guid}/confirm")]
    public async Task<ActionResult<PaymentResponse>> Confirm( Guid id, CancellationToken ct)
    {
        var payment = await service.ConfirmAsync(id, ct);

        if (payment is null)
        {
            return Problem(
                statusCode: 404,
                title: "Платёж не найден.");
        }

        return Ok(payment);
    }
}
