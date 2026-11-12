using System.ComponentModel.DataAnnotations;
using Library.Donations.Api.Clients;
using Library.Donations.Api.Contracts;
using Library.Donations.Api.Data;
using Library.Donations.Api.Infrastructure;
using Library.Donations.Api.Models.DbModels;
using Library.Donations.Api.Models.Responses;
using Library.Donations.Api.Services.Interface;
using Microsoft.EntityFrameworkCore;
namespace Library.Donations.Api.Services
{
    public class DonationService(DonationsDbContext db, DependenciesClient clients, ILogger<DonationService> logger) : IDonationService
    {
        private static void Validate(object r) => Validator.ValidateObject(r, new ValidationContext(r), true);
        private static void Page(int page, int size)
        {
            if (page < 1 || page > 1000000 || size < 1 || size > 100)
                throw new ApiException(400, "Недопустимые параметры страницы.");
        }
        public async Task<DonationResponse> CreateAsync(CreateDonationRequest r, CancellationToken ct)
        {
            Validate(r);
            await clients.RequireReaderAsync(r.ReaderId, ct);
            if (r.DemandId.HasValue)
            {
                var demand = await db.Demands.AsNoTracking().SingleOrDefaultAsync(x => x.Id == r.DemandId, ct) ?? throw new ApiException(404, "Запрос библиотеки не найден.");
                if (!demand.IsOpen)
                    throw new ApiException(409, "Запрос библиотеки закрыт.");
                r.Title = demand.Title;
                r.Author = demand.Author;
                r.Isbn = demand.Isbn;
            }
            var item = new Donation { ReaderId = r.ReaderId, DemandId = r.DemandId, Title = r.Title.Trim(), Author = r.Author.Trim(), Isbn = r.Isbn, Condition = r.Condition.Trim() };
            db.Donations.Add(item);
            await db.SaveChangesAsync(ct);
            return Map(item);
        }
        public async Task<DonationResponse> GetAsync(Guid id, CancellationToken ct) => Map(await Find(id, ct));
        private async Task<Donation> Find(Guid id, CancellationToken ct) => await db.Donations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ApiException(404, "Заявка не найдена.");
        public async Task<PagedResponse<DonationResponse>> ListAsync(int page, int pageSize, Guid? readerId, Guid? demandId, CancellationToken ct)
        {
            Page(page, pageSize);
            var q = db.Donations.AsNoTracking();
            if (readerId.HasValue)
                q = q.Where(x => x.ReaderId == readerId);
            if (demandId.HasValue)
                q = q.Where(x => x.DemandId == demandId);
            var count = await q.CountAsync(ct);
            var items = await q.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return new(items.Select(Map).ToList(), count, page, pageSize);
        }
        public async Task<DonationResponse> ApproveAsync(Guid id, ApproveDonationRequest r, CancellationToken ct)
        {
            var current = await Find(id, ct);
            if (current.Status == "Approved" && (r.BookId == Guid.Empty || current.BookId == r.BookId))
                return Map(current);
            if (current.Status != "Pending")
                throw new ApiException(409, "Можно одобрить только новую заявку.");
            var book = r.BookId == Guid.Empty ? await clients.EnsureEditionAsync(current.Title, current.Author, current.Isbn, ct) : await clients.GetBookAsync(r.BookId, ct);
            r.BookId = book.Id;
            if (current.Isbn != null && current.Isbn != book.Isbn)
                throw new ApiException(400, "Выбрано другое издание: ISBN не совпадает.");
            await db.Donations.Where(x => x.Id == id && x.Status == "Pending").ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Approved").SetProperty(x => x.BookId, (Guid?)r.BookId), ct);
            current = await Find(id, ct);
            if (current.Status != "Approved" || current.BookId != r.BookId)
                throw new ApiException(409, "Состояние заявки изменилось.");
            return Map(current);
        }
        public async Task<DonationResponse> RejectAsync(Guid id, RejectDonationRequest r, CancellationToken ct)
        {
            Validate(r);
            await db.Donations.Where(x => x.Id == id && x.Status == "Pending").ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Rejected").SetProperty(x => x.RejectionReason, r.Reason.Trim()), ct);
            var current = await Find(id, ct);
            if (current.Status != "Rejected" || current.RejectionReason != r.Reason.Trim())
                throw new ApiException(409, "Отклонить можно только новую заявку.");
            return Map(current);
        }
        public async Task<DonationResponse> ReceiveAsync(Guid id, CancellationToken ct)
        {
            var item = await Find(id, ct);
            if (item.Status == "Received")
                return Map(item);
            await db.Donations.Where(x => x.Id == id && x.Status == "Approved").ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Receiving"), ct);
            item = await Find(id, ct);
            if (item.Status != "Receiving" || item.BookId == null)
                throw new ApiException(409, "Сначала одобрите заявку.");
            // Stable copy ID makes retries safe after a lost response or a local database failure.
            var copyId = await clients.ReceiveCopyAsync(item.Id, item.BookId.Value, ct);
            var now = DateTime.UtcNow;
            await db.Donations.Where(x => x.Id == id && x.Status == "Receiving").ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Received").SetProperty(x => x.CopyId, (Guid?)copyId).SetProperty(x => x.ReceivedAtUtc, (DateTime?)now), ct);
            logger.LogInformation("Donation {DonationId} received as copy {CopyId}", id, copyId);
            return Map(await Find(id, ct));
        }
        public async Task<DemandResponse> CreateDemandAsync(CreateDemandRequest r, CancellationToken ct)
        {
            Validate(r);
            var item = new BookDemand { Title = r.Title.Trim(), Author = r.Author.Trim(), Isbn = r.Isbn, InterestedCount = r.InterestedCount, Note = r.Note.Trim() };
            db.Demands.Add(item);
            await db.SaveChangesAsync(ct);
            return await GetDemandAsync(item.Id, ct);
        }
        private IQueryable<DemandResponse> DemandQuery() => db.Demands.AsNoTracking().Where(x => !x.PendingReview).Select(x => new DemandResponse { Id = x.Id, Title = x.Title, Author = x.Author, Isbn = x.Isbn, InterestedCount = x.InterestedCount, Note = x.Note, IsOpen = x.IsOpen, ReceivedCopies = db.Donations.Count(d => d.DemandId == x.Id && d.Status == "Received"), CreatedAtUtc = x.CreatedAtUtc });
        public async Task<DemandResponse> GetDemandAsync(Guid id, CancellationToken ct) => await DemandQuery().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ApiException(404, "Запрос библиотеки не найден.");
        public async Task<PagedResponse<DemandResponse>> ListDemandsAsync(int page, int pageSize, bool? isOpen, CancellationToken ct)
        {
            Page(page, pageSize);
            var q = DemandQuery();
            if (isOpen.HasValue)
                q = q.Where(x => x.IsOpen == isOpen);
            var count = await q.CountAsync(ct);
            var items = await q.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return new(items, count, page, pageSize);
        }
        public async Task<DemandResponse> UpdateDemandAsync(Guid id, UpdateDemandRequest r, CancellationToken ct)
        {
            Validate(r);
            await db.Demands.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.InterestedCount, r.InterestedCount).SetProperty(x => x.IsOpen, r.IsOpen), ct);
            return await GetDemandAsync(id, ct);
        }
        private static DonationResponse Map(Donation x) => new(x.Id, x.ReaderId, x.DemandId, x.Title, x.Author, x.Isbn, x.Condition, x.Status, x.BookId, x.CopyId, x.RejectionReason, x.CreatedAtUtc, x.ReceivedAtUtc);
    }
}

