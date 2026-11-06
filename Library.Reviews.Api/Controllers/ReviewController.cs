using Library.Reviews.Api.Contracts;
using Library.Reviews.Api.Models.Responses;
using Library.Reviews.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
namespace Library.Reviews.Api.Controllers
{
    [ApiController, Route("api/reviews")]
    public class ReviewController(IReviewService service) : ControllerBase
    {
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<ReviewResponse>> Update(Guid id, UpdateReviewRequest request, CancellationToken ct)
        {
            var item = await service.UpdateAsync(id, request, ct);
            return item == null ? NotFound() : Ok(item);
        }
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct) => await service.DeleteAsync(id, ct) ? NoContent() : NotFound();
        [HttpGet("books/{bookId:guid}/rating")]
        public async Task<ActionResult<RatingResponse>> Rating(Guid bookId, CancellationToken ct) => Ok(await service.RatingAsync(bookId, ct));
        [HttpPost]
        public async Task<ActionResult<ReviewResponse>> Create(CreateReviewRequest request, CancellationToken ct)
        {
            var item = await service.CreateAsync(request, ct);
            return CreatedAtAction(nameof(Get), new
            {
                id = item.Id
            }, item);
        }
        [HttpGet("{id:guid}")]
        public async Task<ActionResult<ReviewResponse>> Get(Guid id, CancellationToken ct)
        {
            var item = await service.GetAsync(id, ct);
            return item == null ? NotFound() : Ok(item);
        }
        [HttpGet] public async Task<ActionResult<PagedResponse<ReviewResponse>>> List(CancellationToken ct, int page = 1, int pageSize = 20, Guid? bookId = null, string? search = null) => Ok(await service.ListAsync(page, pageSize, bookId, search, ct));

    }
}



