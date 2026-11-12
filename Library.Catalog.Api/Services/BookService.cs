using Library.Catalog.Api.Contracts;
using Library.Catalog.Api.Models.DbModels;
using Library.Catalog.Api.Models.Responses;
using Library.Catalog.Api.Data;
using Library.Catalog.Api.Services.Interface;
using Library.Catalog.Api.Clients;
using Library.Catalog.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
namespace Library.Catalog.Api.Services
{
    public class BookService(CatalogDbContext db, ILogger<BookService> logger) : IBookService
    {
        public async Task<BookResponse> CreateAsync(CreateBookRequest r, CancellationToken ct)
        {
            Validator.ValidateObject(r, new ValidationContext(r), true);
            if (string.IsNullOrWhiteSpace(r.Title) || string.IsNullOrWhiteSpace(r.Author))
                throw new ApiException(400, "Название и автор обязательны.");
            var item = new Book { Title = r.Title.Trim(), Author = r.Author.Trim(), Isbn = r.Isbn };
            item.Genre = string.IsNullOrWhiteSpace(r.Genre) ? null : r.Genre.Trim();
            db.Items.Add(item);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Created Book {Id}", item.Id);
            return Map(item);
        }
        public async Task<BookResponse?> GetAsync(Guid id, CancellationToken ct)
        {
            var item = await db.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            return item == null ? null : Map(item);
        }
        public async Task<PagedResponse<BookResponse>> ListAsync(int page, int pageSize, Guid? bookId, string? search, CancellationToken ct)
        {
            if (page < 1 || page > 1000000 || pageSize < 1 || pageSize > 100)
                throw new ApiException(400, "page: 1..1000000; pageSize: 1..100.");
            var q = db.Items.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(x => x.Title.Contains(search) || x.Author.Contains(search));
            var count = await q.CountAsync(ct);
            var items = await q.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return new(items.Select(Map).ToList(), count, page, pageSize);
        }

        public async Task<BookResponse?> UpdateAsync(Guid id, CreateBookRequest r, CancellationToken ct)
        {
            Validator.ValidateObject(r, new ValidationContext(r), true);
            if (string.IsNullOrWhiteSpace(r.Title) || string.IsNullOrWhiteSpace(r.Author))
                throw new ApiException(400, "Название и автор обязательны.");
            var item = await db.Items.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item == null)
                return null;
            item.Title = r.Title.Trim();
            item.Author = r.Author.Trim();
            item.Isbn = r.Isbn;
            if (r.Genre is not null)
                item.Genre = string.IsNullOrWhiteSpace(r.Genre) ? null : r.Genre.Trim();
            await db.SaveChangesAsync(ct);
            return Map(item);
        }
        private static BookResponse Map(Book x) => new(x.Id, x.Title, x.Author, x.Isbn, x.CreatedAtUtc, x.Genre);
    }
}




