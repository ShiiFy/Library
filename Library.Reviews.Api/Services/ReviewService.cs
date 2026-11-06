using Library.Reviews.Api.Contracts;
using Library.Reviews.Api.Models.DbModels;
using Library.Reviews.Api.Models.Responses;
using Library.Reviews.Api.Data;
using Library.Reviews.Api.Services.Interface;
using Library.Reviews.Api.Clients;
using Library.Reviews.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
namespace Library.Reviews.Api.Services
{
    public class ReviewService(ReviewsDbContext db, DependenciesClient dependencies, ILogger<ReviewService> logger) : IReviewService
    {
        public async Task<ReviewResponse> CreateAsync(CreateReviewRequest r, CancellationToken ct)
        {
            Validator.ValidateObject(r, new ValidationContext(r), true);
            await dependencies.RequireAsync("Catalog", "books", r.BookId, ct);
            await dependencies.RequireAsync("Readers", "readers", r.ReaderId, ct);
            if (string.IsNullOrWhiteSpace(r.Text))
                throw new ApiException(400, "Текст обязателен.");
            var item = new Review { BookId = r.BookId, ReaderId = r.ReaderId, Rating = r.Rating, Text = r.Text.Trim() };
            db.Items.Add(item);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Created Review {Id}", item.Id);
            return Map(item);
        }
        public async Task<ReviewResponse?> GetAsync(Guid id, CancellationToken ct)
        {
            var item = await db.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            return item == null ? null : Map(item);
        }
        public async Task<PagedResponse<ReviewResponse>> ListAsync(int page, int pageSize, Guid? bookId, string? search, CancellationToken ct)
        {
            if (page < 1 || page > 1000000 || pageSize < 1 || pageSize > 100)
                throw new ApiException(400, "page: 1..1000000; pageSize: 1..100.");
            var q = db.Items.AsNoTracking();
            if (bookId.HasValue)
                q = q.Where(x => x.BookId == bookId.Value);
            var count = await q.CountAsync(ct);
            var items = await q.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return new(items.Select(Map).ToList(), count, page, pageSize);
        }

        public async Task<ReviewResponse?> UpdateAsync(Guid id, UpdateReviewRequest r, CancellationToken ct)
        {
            Validator.ValidateObject(r, new ValidationContext(r), true);
            if (string.IsNullOrWhiteSpace(r.Text))
                throw new ApiException(400, "Текст обязателен.");
            var item = await db.Items.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item == null)
                return null;
            item.Rating = r.Rating;
            item.Text = r.Text.Trim();
            await db.SaveChangesAsync(ct);
            return Map(item);
        }
        public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
        {
            return await db.Items.Where(x => x.Id == id).ExecuteDeleteAsync(ct) > 0;
        }
        public async Task<RatingResponse> RatingAsync(Guid bookId, CancellationToken ct)
        {
            await dependencies.RequireAsync("Catalog", "books", bookId, ct);
            var result = await db.Items.Where(x => x.BookId == bookId).GroupBy(x => x.BookId)
             .Select(g => new RatingResponse(g.Key, g.Count(), g.Average(x => (double)x.Rating))).SingleOrDefaultAsync(ct);
            return result ?? new RatingResponse(bookId, 0, null);
        }
        private static ReviewResponse Map(Review x) => new(x.Id, x.BookId, x.ReaderId, x.Rating, x.Text, x.CreatedAtUtc);
    }
}



