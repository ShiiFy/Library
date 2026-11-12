using Library.Recommendations.Api.Clients;
using Library.Recommendations.Api.Contracts;
using Library.Recommendations.Api.Data;
using Library.Recommendations.Api.Models.DbModels;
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
            var preference = await ReadPreferenceAsync(readerId, ct);
            return new(readerId, preference?.PreferredAuthor ?? "");
        }

        public async Task SelectBookAsync(Guid readerId, Guid bookId, CancellationToken ct)
        {
            if (bookId == Guid.Empty)
                throw new ApiException(400, "Выберите книгу.");

            await Task.WhenAll(client.ReaderAsync(readerId, ct), client.VerifyBookAsync(bookId, ct));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO reader_preferences ("ReaderId", "PreferredAuthor", "LastSelectedBookId")
                VALUES ({readerId}, '', {bookId})
                ON CONFLICT ("ReaderId") DO UPDATE
                SET "LastSelectedBookId" = EXCLUDED."LastSelectedBookId"
                WHERE reader_preferences."LastSelectedBookId" IS DISTINCT FROM EXCLUDED."LastSelectedBookId"
                """, ct);
        }

        private async Task<ReaderPreference?> ReadPreferenceAsync(Guid readerId, CancellationToken ct)
        {
            await client.ReaderAsync(readerId, ct);
            return await db.Preferences.AsNoTracking().SingleOrDefaultAsync(x => x.ReaderId == readerId, ct);
        }

        public async Task<IReadOnlyList<RecommendationResponse>> GetAsync(Guid readerId, int limit, CancellationToken ct)
        {
            if (limit < 1 || limit > 50)
                throw new ApiException(400, "limit: 1..50.");
            var preference = await ReadPreferenceAsync(readerId, ct);
            var booksTask = client.AllAsync<LibraryClient.Book>("Catalog", "books", ct);
            var reviewsTask = client.AllAsync<LibraryClient.Review>("Reviews", "reviews", ct);
            await Task.WhenAll(booksTask, reviewsTask);
            var books = await booksTask;
            var reviews = await reviewsTask;
            var ownReviews = reviews.Where(review => review.ReaderId == readerId).ToList();
            var excluded = ownReviews.Select(review => review.BookId).ToHashSet();
            excluded.UnionWith(await client.LoanHistoryAsync(readerId, ct));

            var likedBooks = ownReviews.Where(review => review.Rating >= 4).Select(review => review.BookId).ToHashSet();
            var preferredAuthors = books.Where(book => likedBooks.Contains(book.Id))
                .Select(book => book.Author).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(preference?.PreferredAuthor))
                preferredAuthors.Add(preference.PreferredAuthor);

            var selectedBook = books.Find(book => book.Id == preference?.LastSelectedBookId);
            if (selectedBook is not null)
                excluded.Add(selectedBook.Id);

            var scores = reviews.GroupBy(review => review.BookId)
                .ToDictionary(group => group.Key, group => (group.Sum(review => review.Rating) + 15.0) / (group.Count() + 5));
            return books.Where(book => !excluded.Contains(book.Id))
                .Select(book =>
                {
                    var sameAuthor = string.Equals(book.Author, selectedBook?.Author, StringComparison.OrdinalIgnoreCase);
                    var sameGenre = !string.IsNullOrWhiteSpace(selectedBook?.Genre)
                        && string.Equals(book.Genre, selectedBook.Genre, StringComparison.OrdinalIgnoreCase);
                    var preferredAuthor = preferredAuthors.Contains(book.Author);
                    var score = scores.GetValueOrDefault(book.Id, 3) + (sameAuthor ? 6 : sameGenre ? 4 : preferredAuthor ? 2 : 0);
                    var reason = sameAuthor ? $"Тот же автор, что у книги «{selectedBook!.Title}»"
                        : sameGenre ? $"Тот же жанр · {book.Genre}"
                        : preferredAuthor ? "Автор из ваших предпочтений или положительных оценок"
                        : scores.ContainsKey(book.Id) ? "По оценкам читателей" : "Книга для знакомства";
                    return (SameAuthor: sameAuthor, SameGenre: sameGenre, Recommendation: new RecommendationResponse(
                        book.Id, book.Title, book.Author, Math.Round(score, 3), reason, book.Genre));
                })
                .OrderByDescending(item => item.SameAuthor)
                .ThenByDescending(item => item.SameGenre)
                .ThenByDescending(item => item.Recommendation.Score)
                .ThenBy(item => item.Recommendation.BookId)
                .Take(limit)
                .Select(item => item.Recommendation)
                .ToList();
        }
    }
}

