using Library.Logging.Api.Contracts;
using Library.Logging.Api.Models.Responses;
using Library.Logging.Api.Models.DbModels;
using Library.Logging.Api.Data;
using Library.Logging.Api.Services.Interface;
using Library.Logging.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.ComponentModel.DataAnnotations;
namespace Library.Logging.Api.Services
{
    public class LogService(LoggingDbContext db) : ILogService
    {
        public async Task<LogResponse> CreateAsync(CreateLogRequest r, CancellationToken ct)
        {
            Validator.ValidateObject(r, new ValidationContext(r), true);
            if (r.Id == Guid.Empty)
                throw new ApiException(400, "Id события обязателен.");
            var old = await db.Logs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == r.Id, ct);
            if (old != null)
                return Replay(old, r);
            var item = new LogEntry { Id = r.Id, Service = r.Service.Trim(), Level = r.Level, Message = r.Message, RequestId = r.RequestId };
            db.Logs.Add(item);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { db.Entry(item).State = EntityState.Detached; return Replay(await db.Logs.AsNoTracking().SingleAsync(x => x.Id == r.Id, ct), r); }
            return Map(item);
        }
        private static LogResponse Replay(LogEntry x, CreateLogRequest r)
        {
            if (x.Service != r.Service.Trim() || x.Level != r.Level || x.Message != r.Message || x.RequestId != r.RequestId)
                throw new ApiException(409, "Id события уже занят.");
            return Map(x);
        }
        public async Task<LogResponse?> GetAsync(Guid id, CancellationToken ct)
        {
            var x = await db.Logs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            return x == null ? null : Map(x);
        }
        public async Task<LogPage> ListAsync(int page, int pageSize, string? service, string? level, string? requestId, string? activity, CancellationToken ct)
        {
            if (page < 1 || page > 1000000 || pageSize < 1 || pageSize > 100)
                throw new ApiException(400, "Некорректная страница.");
            var q = db.Logs.AsNoTracking();
            if (service != null)
                q = q.Where(x => x.Service == service);
            if (level != null)
                q = q.Where(x => x.Level == level);
            if (requestId != null)
                q = q.Where(x => x.RequestId == requestId);
            if (activity == "reservations")
                q = q.Where(x => x.Service == "reservations" &&
                    (x.Message.StartsWith("POST /api/reservations/") || x.Message.StartsWith("POST /api/reservations ")));
            else if (activity == "changes")
                q = q.Where(x => x.Message.StartsWith("POST ") || x.Message.StartsWith("PUT ") || x.Message.StartsWith("PATCH ") || x.Message.StartsWith("DELETE "));
            else if (!string.IsNullOrEmpty(activity))
                throw new ApiException(400, "Неизвестный фильтр журнала.");
            var count = await q.CountAsync(ct);
            var items = await q.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return new(items.Select(Map).ToList(), count, page, pageSize);
        }
        private static LogResponse Map(LogEntry x) => new(x.Id, x.Service, x.Level, x.Message, x.RequestId, x.CreatedAtUtc);
    }
}
