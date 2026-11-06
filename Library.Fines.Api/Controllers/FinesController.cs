using Library.Fines.Api.Contracts;
using Library.Fines.Api.Models.Responses;
using Library.Fines.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;

namespace Library.Fines.Api.Controllers
{
    [ApiController]
    [Route("api/fines")]
    public class FinesController : ControllerBase
    {
        private readonly IFineService _fineService;

        public FinesController(IFineService fineService)
        {
            _fineService = fineService;
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<FineResponse>> GetById(
            Guid id,
            CancellationToken cancellationToken)
        {
            var fine = await _fineService.GetByIdAsync(id, cancellationToken);

            if (fine is null)
                return Problem(statusCode: 404, title: "Штраф не найден.");

            return Ok(fine);
        }

        [HttpPost]
        public async Task<ActionResult<FineResponse>> Create(
            CreateFineRequest request,
            CancellationToken cancellationToken)
        {
            var fine = await _fineService.CreateAsync(request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = fine.Id },
                fine);
        }

        [HttpPost("{id:guid}/cancel")]
        public async Task<ActionResult<FineResponse>> Cancel(
            Guid id,
            CancellationToken cancellationToken)
        {
            var fine = await _fineService.CancelAsync(id, cancellationToken);

            if (fine is null)
                return Problem(statusCode: 404, title: "Штраф не найден.");

            return Ok(fine);
        }

        [HttpGet]
        public async Task<ActionResult<PagedResponse<FineResponse>>> GetList(
            [FromQuery] GetFinesRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _fineService.GetListAsync(
                request,
                cancellationToken);

            return Ok(result);
        }

        [HttpGet("readers/{readerId:guid}/debt")]
        public async Task<ActionResult<ReaderDebtResponse>> GetReaderDebt(
            Guid readerId,
            CancellationToken cancellationToken)
        {
            var result = await _fineService.GetReaderDebtAsync(
                readerId,
                cancellationToken);

            return Ok(result);
        }

        [HttpPut("{id:guid}/settlement")]
        public async Task<IActionResult> Settle( Guid id,[FromBody] SettleFineRequest request,
                    CancellationToken cancellationToken)
        {
            var found = await _fineService.SettleAsync(
                id,
                request,
                cancellationToken);

            if (!found)
            {
                return Problem(
                    statusCode: 404,
                    title: "Штраф не найден.");
            }

            return NoContent();
        }
    }
}
