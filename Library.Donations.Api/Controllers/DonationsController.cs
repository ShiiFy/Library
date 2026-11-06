using Library.Donations.Api.Contracts;
using Library.Donations.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
namespace Library.Donations.Api.Controllers
{
    [ApiController, Route("api/donations")]
    public class DonationsController(IDonationService service) : ControllerBase
    {
        [HttpPost]
        public async Task<IActionResult> Create(CreateDonationRequest r, CancellationToken ct)
        {
            var item = await service.CreateAsync(r, ct);
            return CreatedAtAction(nameof(Get), new
            {
                id = item.Id
            }, item);
        }
        [HttpGet("{id:guid}")] public async Task<IActionResult> Get(Guid id, CancellationToken ct) => Ok(await service.GetAsync(id, ct));
        [HttpGet] public async Task<IActionResult> List(CancellationToken ct, int page = 1, int pageSize = 20, Guid? readerId = null, Guid? demandId = null) => Ok(await service.ListAsync(page, pageSize, readerId, demandId, ct));
        [HttpPost("{id:guid}/approve")] public async Task<IActionResult> Approve(Guid id, ApproveDonationRequest r, CancellationToken ct) => Ok(await service.ApproveAsync(id, r, ct));
        [HttpPost("{id:guid}/reject")] public async Task<IActionResult> Reject(Guid id, RejectDonationRequest r, CancellationToken ct) => Ok(await service.RejectAsync(id, r, ct));
        [HttpPost("{id:guid}/receive")] public async Task<IActionResult> Receive(Guid id, CancellationToken ct) => Ok(await service.ReceiveAsync(id, ct));
    }
}
