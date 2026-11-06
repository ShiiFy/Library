using Library.Recommendations.Api.Clients;
using Library.Recommendations.Api.Contracts;
using Library.Recommendations.Api.Data;
using Library.Recommendations.Api.Models.Responses;
using Library.Recommendations.Api.Services.Interface;
using Library.Recommendations.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
namespace Library.Recommendations.Api.Services
{
    public class RecommendationService(RecommendationsDbContext db, LibraryClient client) : IRecommendationService
    {
        public async Task<PreferenceResponse> SetAsync(Guid readerId, SetPreferenceRequest r, CancellationToken ct)
        {
            Validator.ValidateObject(r, new ValidationContext(r), true);
            await client.ReaderAsync(readerId, ct);
            var author = r.PreferredAuthor.Trim();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO reader_preferences (\"ReaderId\", \"PreferredAuthor\") VALUES ({readerId}, {author}) ON CONFLICT (\"ReaderId\") DO UPDATE SET \"PreferredAuthor\" = EXCLUDED.\"PreferredAuthor\"", ct);
            return new(readerId, author);
        }
        public async Task<PreferenceResponse> GetPreferenceAsync(Guid readerId, CancellationToken ct)
        {
            await client.ReaderAsync(readerId, ct);
            var x = await db.Preferences.AsNoTracking().SingleOrDefaultAsync(x => x.ReaderId == readerId, ct);
            return new(readerId, x?.PreferredAuthor ?? "");
        }
        public async Task<IReadOnlyList<RecommendationResponse>> GetAsync(Guid readerId, int limit, CancellationToken ct)
        {
            if (limit < 1 || limit > 50)
                throw new ApiException(400, "limit: 1..50.");
            var pref = await GetPreferenceAsync(readerId, ct);
            var booksTask = client.AllAsync<LibraryClient.Book>("Catalog", "books", ct);
            var reviewsTask = client.AllAsync<LibraryClient.Review>("Reviews", "reviews", ct);
            await Task.WhenAll(booksTask, reviewsTask);
            var books = await booksTask;
            var reviews = await reviewsTask;
            var rated = reviews.Where(x => x.ReaderId == readerId).Select(x => x.BookId).ToHashSet();
            rated.UnionWith(await client.LoanHistoryAsync(readerId,ct));
            var liked = reviews.Where(x => x.ReaderId == readerId && x.Rating >= 4).Select(x => x.BookId).ToHashSet();
            var authors = books.Where(x => liked.Contains(x.Id)).Select(x => x.Author).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (pref.PreferredAuthor.Length > 0)
                authors.Add(pref.PreferredAuthor);
            var scores = reviews.GroupBy(x => x.BookId).ToDictionary(g => g.Key, g => (g.Sum(x => x.Rating) + 15.0) / (g.Count() + 5));
            return books.Where(x => !rated.Contains(x.Id)).Select(x => { var match = authors.Contains(x.Author); var score = scores.GetValueOrDefault(x.Id, 3) + (match ? 2 : 0); return new RecommendationResponse(x.Id, x.Title, x.Author, Math.Round(score, 3), match ? "Автор из ваших предпочтений или положительных оценок" : scores.ContainsKey(x.Id) ? "По оценкам читателей" : "Книга для знакомства"); }).OrderByDescending(x => x.Score).ThenBy(x => x.BookId).Take(limit).ToList();
        }
    }
}

