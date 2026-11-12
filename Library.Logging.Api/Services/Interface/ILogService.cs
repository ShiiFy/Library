using Library.Logging.Api.Contracts;
using Library.Logging.Api.Models.Responses;
namespace Library.Logging.Api.Services.Interface
{
    public interface ILogService
    {
        Task<LogResponse> CreateAsync(CreateLogRequest r, CancellationToken ct); Task<LogResponse?> GetAsync(Guid id, CancellationToken ct); Task<LogPage> ListAsync(int page, int pageSize, string? service, string? level, string? requestId, string? activity, CancellationToken ct);
    }
}

