using Library.Recommendations.Api.Contracts;
using Library.Recommendations.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
namespace Library.Recommendations.Api.Controllers
{
    [ApiController, Route("api/recommendations/readers/{readerId:guid}")]
    public class RecommendationsController(IRecommendationService service) : ControllerBase
    {
        [HttpGet] public async Task<IActionResult> Get(Guid readerId, CancellationToken ct, int limit = 10) => Ok(await service.GetAsync(readerId, limit, ct));
        [HttpGet("preferences")] public async Task<IActionResult> GetPreference(Guid readerId, CancellationToken ct) => Ok(await service.GetPreferenceAsync(readerId, ct));
        [HttpPut("preferences")] public async Task<IActionResult> Set(Guid readerId, SetPreferenceRequest r, CancellationToken ct) => Ok(await service.SetAsync(readerId, r, ct));

        [HttpPut("selection")]
        public async Task<IActionResult> SelectBook(Guid readerId, SelectBookRequest request, CancellationToken ct)
        {
            await service.SelectBookAsync(readerId, request.BookId, ct);
            return NoContent();
        }
    }
}
