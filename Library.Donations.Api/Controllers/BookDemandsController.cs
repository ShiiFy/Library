using Library.Donations.Api.Contracts;
using Library.Donations.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Library.Donations.Api.Data;
using Library.Donations.Api.Clients;
using Library.Donations.Api.Models.DbModels;
namespace Library.Donations.Api.Controllers
{
    [ApiController, Route("api/book-demands")]
    public class BookDemandsController(IDonationService service, DonationsDbContext db, DependenciesClient clients) : ControllerBase
    {
        [HttpPost("/api/demand-submissions")]
        public async Task<IActionResult> Submit(CreateDemandRequest request, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(request.Isbn)) return BadRequest("Укажите ISBN.");
            if (await clients.FindEditionAsync(request.Isbn, ct) != null)
                return Conflict(new { detail = "Это издание уже есть в каталоге." });
            db.Demands.Add(new BookDemand { Title = request.Title.Trim(), Author = request.Author.Trim(),
                RequesterId = HttpContext.Items["LibraryUserId"] as Guid?, Isbn = request.Isbn, PendingReview = true, IsOpen = false, InterestedCount = 1 });
            await db.SaveChangesAsync(ct);
            return Accepted();
        }

        [HttpGet("/api/demand-submissions")]
        public async Task<IActionResult> Pending(CancellationToken ct) =>
            Ok(await db.Demands.AsNoTracking().Where(x => x.PendingReview)
                .OrderBy(x => x.CreatedAtUtc).Select(x => new { x.Id, x.Title, x.Author, x.Isbn }).ToListAsync(ct));

        [HttpPost("/api/demand-submissions/{id:guid}/approve")]
        public async Task<IActionResult> Publish(Guid id, CancellationToken ct)
        {
            var item = await db.Demands.FirstOrDefaultAsync(x => x.Id == id && x.PendingReview, ct);
            if (item == null) return NotFound();
            if (await clients.FindEditionAsync(item.Isbn!, ct) != null)
                return Conflict(new { detail = "Издание уже добавлено в каталог." });
            item.PendingReview = false;
            item.IsOpen = true;
            await db.SaveChangesAsync(ct);
            return NoContent();
        }

        [HttpPost("/api/demand-submissions/{id:guid}/reject")]
        public async Task<IActionResult> Reject(Guid id, CancellationToken ct)
        {
            await db.Demands.Where(x => x.Id == id && x.PendingReview).ExecuteDeleteAsync(ct);
            return NoContent();
        }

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
