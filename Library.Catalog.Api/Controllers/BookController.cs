using Library.Catalog.Api.Contracts;
using Library.Catalog.Api.Models.Responses;
using Library.Catalog.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
namespace Library.Catalog.Api.Controllers
{
    [ApiController, Route("api/books")]
    public class BookController(IBookService service) : ControllerBase
    {
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<BookResponse>> Update(Guid id, CreateBookRequest request, CancellationToken ct)
        {
            var item = await service.UpdateAsync(id, request, ct);
            return item == null ? NotFound() : Ok(item);
        }
        [HttpPost]
        public async Task<ActionResult<BookResponse>> Create(CreateBookRequest request, CancellationToken ct)
        {
            var item = await service.CreateAsync(request, ct);
            return CreatedAtAction(nameof(Get), new
            {
                id = item.Id
            }, item);
        }
        [HttpGet("{id:guid}")]
        public async Task<ActionResult<BookResponse>> Get(Guid id, CancellationToken ct)
        {
            var item = await service.GetAsync(id, ct);
            return item == null ? NotFound() : Ok(item);
        }
        [HttpGet] public async Task<ActionResult<PagedResponse<BookResponse>>> List(CancellationToken ct, int page = 1, int pageSize = 20, Guid? bookId = null, string? search = null) => Ok(await service.ListAsync(page, pageSize, bookId, search, ct));

    }
}



