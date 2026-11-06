using Library.Donations.Api.Contracts;
using Library.Donations.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
namespace Library.Donations.Api.Controllers
{
    [ApiController, Route("api/book-demands")]
    public class BookDemandsController(IDonationService service) : ControllerBase
    {
        [HttpPost]
        public async Task<IActionResult> Create(CreateDemandRequest r, CancellationToken ct)
        {
            var item = await service.CreateDemandAsync(r, ct);
            return CreatedAtAction(nameof(Get), new
            {
                id = item.Id
            }, item);
        }
        [HttpGet("{id:guid}")] public async Task<IActionResult> Get(Guid id, CancellationToken ct) => Ok(await service.GetDemandAsync(id, ct));
        [HttpGet] public async Task<IActionResult> List(CancellationToken ct, int page = 1, int pageSize = 20, bool? isOpen = true) => Ok(await service.ListDemandsAsync(page, pageSize, isOpen, ct));
        [HttpPut("{id:guid}")] public async Task<IActionResult> Update(Guid id, UpdateDemandRequest r, CancellationToken ct) => Ok(await service.UpdateDemandAsync(id, r, ct));
    }
}
