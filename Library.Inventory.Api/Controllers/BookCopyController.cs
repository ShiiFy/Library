using Library.Inventory.Api.Contracts;
using Library.Inventory.Api.Models.Responses;
using Library.Inventory.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
namespace Library.Inventory.Api.Controllers
{
    [ApiController, Route("api/copies")]
    public class BookCopyController(IBookCopyService service) : ControllerBase
    {
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<BookCopyResponse>> Ensure(Guid id, CreateBookCopyRequest request, CancellationToken ct) => Ok(await service.EnsureAsync(id, request, ct));
        [HttpPost]
        public async Task<ActionResult<BookCopyResponse>> Create(CreateBookCopyRequest request, CancellationToken ct)
        {
            var item = await service.CreateAsync(request, ct);
            return CreatedAtAction(nameof(Get), new
            {
                id = item.Id
            }, item);
        }
        [HttpGet("{id:guid}")]
        public async Task<ActionResult<BookCopyResponse>> Get(Guid id, CancellationToken ct)
        {
            var item = await service.GetAsync(id, ct);
            return item == null ? NotFound() : Ok(item);
        }
        [HttpGet] public async Task<ActionResult<PagedResponse<BookCopyResponse>>> List(CancellationToken ct, int page = 1, int pageSize = 20, Guid? bookId = null, string? search = null) => Ok(await service.ListAsync(page, pageSize, bookId, search, ct));
        [HttpPost("{id:guid}/state")] public async Task<ActionResult<BookCopyResponse>> State(Guid id, StateRequest request, CancellationToken ct) => Ok(await service.StateAsync(id, request, ct));
    }
}



