using Library.Readers.Api.Contracts;
using Library.Readers.Api.Models.Responses;
using Library.Readers.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace Library.Readers.Api.Controllers
{
    [ApiController]
    [Route("api/readers")]
    public class ReadersController : ControllerBase
    {
        private readonly IReaderService _readerService;

        public ReadersController(IReaderService readerService)
        {
            _readerService = readerService;
        }

        [HttpGet]
        public async Task<ActionResult<PagedResponse<ReaderResponse>>> GetList(
            [FromQuery] GetReadersRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _readerService.GetListAsync(
                request,
                cancellationToken);

            return Ok(result);
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<ReaderResponse>> GetById(
            Guid id,
            CancellationToken cancellationToken)
        {
            var reader = await _readerService.GetByIdAsync(
                id,
                cancellationToken);

            if (reader is null)
            {
                return ReaderNotFound();
            }

            return Ok(reader);
        }

        [HttpPost]
        public async Task<ActionResult<ReaderResponse>> Create(
            [FromBody] CreateReaderRequest request,
            CancellationToken cancellationToken)
        {
            var reader = await _readerService.CreateAsync(
                request,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = reader.Id },
                reader);
        }

        [HttpPut("{id:guid}")]
        public async Task<ActionResult<ReaderResponse>> Update(
            Guid id,
            [FromBody] UpdateReaderRequest request,
            CancellationToken cancellationToken)
        {
            var reader = await _readerService.UpdateAsync(
                id,
                request,
                cancellationToken);

            if (reader is null)
            {
                return ReaderNotFound();
            }

            return Ok(reader);
        }

        [HttpPatch("{id:guid}/block")]
        public async Task<ActionResult<ReaderResponse>> SetBlocked(
            Guid id,
            [FromBody] SetReaderBlockedRequest request,
            CancellationToken cancellationToken)
        {
            var reader = await _readerService.SetBlockedAsync(
                id,
                request.IsBlocked!.Value,
                cancellationToken);

            if (reader is null)
            {
                return ReaderNotFound();
            }

            return Ok(reader);
        }

        private ObjectResult ReaderNotFound()
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Читатель не найден.");
        }
    }
}
