using Library.Logging.Api.Contracts;
using Library.Logging.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
namespace Library.Logging.Api.Controllers
{
    [ApiController, Route("api/logs")]
    public class LogsController(ILogService service) : ControllerBase
    {
        [HttpPost] public async Task<IActionResult> Create(CreateLogRequest r, CancellationToken ct) => Ok(await service.CreateAsync(r, ct));
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> Get(Guid id, CancellationToken ct)
        {
            var x = await service.GetAsync(id, ct);
            return x == null ? NotFound() : Ok(x);
        }
        [HttpGet] public async Task<IActionResult> List(CancellationToken ct, int page = 1, int pageSize = 20, string? source = null, string? level = null, string? requestId = null, string? activity = null) => Ok(await service.ListAsync(page, pageSize, source, level, requestId, activity, ct));
    }
}

