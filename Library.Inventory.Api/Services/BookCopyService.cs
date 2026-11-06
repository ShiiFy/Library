using Library.Inventory.Api.Contracts;
using Library.Inventory.Api.Models.DbModels;
using Library.Inventory.Api.Models.Responses;
using Library.Inventory.Api.Data;
using Library.Inventory.Api.Services.Interface;
using Library.Inventory.Api.Clients;
using Library.Inventory.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
namespace Library.Inventory.Api.Services
{
    public class BookCopyService(InventoryDbContext db, DependenciesClient dependencies, ILogger<BookCopyService> logger) : IBookCopyService
    {
        public async Task<BookCopyResponse> CreateAsync(CreateBookCopyRequest r, CancellationToken ct)
        {
            Validator.ValidateObject(r, new ValidationContext(r), true);
            await dependencies.RequireAsync("Catalog", "books", r.BookId, ct);
            if (string.IsNullOrWhiteSpace(r.InventoryNumber))
                throw new ApiException(400, "Инвентарный номер обязателен.");
            var item = new BookCopy { BookId = r.BookId, InventoryNumber = r.InventoryNumber.Trim() };
            db.Items.Add(item);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Created BookCopy {Id}", item.Id);
            return Map(item);
        }
        public async Task<BookCopyResponse?> GetAsync(Guid id, CancellationToken ct)
        {
            var item = await db.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            return item == null ? null : Map(item);
        }
        public async Task<PagedResponse<BookCopyResponse>> ListAsync(int page, int pageSize, Guid? bookId, string? search, CancellationToken ct)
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
        public async Task<BookCopyResponse> StateAsync(Guid id, StateRequest r, CancellationToken ct)
        {
            if (r.OperationId == Guid.Empty)
                throw new ApiException(400, "OperationId обязателен.");
            var target = r.Action switch
            {
                "reserve" => "Reserved",
                "checkout" => "OnLoan",
                "release" => "Available",
                "return" => "Available",
                "lost" => "Lost",
                _ => throw new ApiException(400, "Допустимы reserve, checkout, release, return, lost.")
            };
            var q = db.Items.Where(x => x.Id == id);
            var reservationId = r.ReservationId ?? r.OperationId;
            q = r.Action switch
            {
                "reserve" => q.Where(x => x.Status == "Available"),
                "checkout" => q.Where(x => x.Status == "Available" ||
                    (x.Status == "Reserved" && (x.OperationId == reservationId ||
                        (r.ReservationId != null && x.OperationId == id)))),
                // Existing copies may still use the copy ID as their operation ID.
                "release" => q.Where(x => x.Status == "Reserved" && (x.OperationId == r.OperationId || x.OperationId == id)),
                _ => q.Where(x => x.Status == "OnLoan" && (x.OperationId == r.OperationId || x.OperationId == id))
            };
            var changed = await q.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, target).SetProperty(x => x.OperationId, (Guid?)r.OperationId), ct);
            var item = await db.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ApiException(404, "Экземпляр не найден.");
            if (changed == 0 && !(item.Status == target && item.OperationId == r.OperationId))
                throw new ApiException(409, "Экземпляр занят другой операцией или переход недопустим.");
            return Map(item);
        }
        // The caller supplies a stable ID, allowing safe retries after a lost response.
        public async Task<BookCopyResponse> EnsureAsync(Guid id, CreateBookCopyRequest r, CancellationToken ct)
        {
            Validator.ValidateObject(r, new ValidationContext(r), true);
            if (id == Guid.Empty || r.BookId == Guid.Empty)
                throw new ApiException(400, "Идентификаторы обязательны.");
            var number = r.InventoryNumber.Trim();
            var existing = await db.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (existing != null)
                return Replay(existing, r.BookId, number);
            await dependencies.RequireAsync("Catalog", "books", r.BookId, ct);
            var item = new BookCopy { Id = id, BookId = r.BookId, InventoryNumber = number };
            db.Items.Add(item);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
            {
                db.Entry(item).State = EntityState.Detached;
                existing = await db.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
                if (existing == null)
                    throw new ApiException(409, "Инвентарный номер уже занят.");
                return Replay(existing, r.BookId, number);
            }
            return Map(item);
        }
        private static BookCopyResponse Replay(BookCopy item, Guid bookId, string number)
        {
            if (item.BookId != bookId || item.InventoryNumber != number)
                throw new ApiException(409, "Этот идентификатор экземпляра уже использован с другими данными.");
            return Map(item);
        }
        private static BookCopyResponse Map(BookCopy x) => new(x.Id, x.BookId, x.InventoryNumber, x.Status, x.OperationId, x.CreatedAtUtc);
    }
}




