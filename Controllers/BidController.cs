using Microsoft.AspNetCore.Mvc;
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;

namespace SeepGame.Controllers
{
    [ApiController]
    [Route("api/games/{gameId:guid}/bid")]
    public class BidController : ControllerBase
    {
        private readonly IBidService _service;

        public BidController(IBidService service) => _service = service;

        [HttpPost("start")]
        [ProducesResponseType(typeof(BidStartSnapshot), 200)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> Start([FromRoute] Guid gameId, [FromBody] StartBidRequest request, CancellationToken ct)
        {
            var snapshot = await _service.StartBidAsync(gameId, request ?? new StartBidRequest(), ct);
            if (snapshot is null) return NotFound(new { message = "Game not found" });
            return Ok(snapshot);
        }

        [HttpPost("place")]
        [ProducesResponseType(typeof(PlaceBidResult), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> Place([FromRoute] Guid gameId, [FromBody] PlaceBidRequest request, CancellationToken ct)
        {
            try
            {
                var res = await _service.PlaceBidAsync(gameId, request, ct);
                if (res is null) return NotFound(new { message = "Bid state not found for this game" });
                return Ok(res);
            }
            catch (ArgumentOutOfRangeException ex) { return BadRequest(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPost("reshuffle")]
        [ProducesResponseType(typeof(BidStartSnapshot), 200)]
        public Task<IActionResult> Reshuffle([FromRoute] Guid gameId, CancellationToken ct)
            => Wrap(_service.ReshuffleAsync(gameId, ct));

        private static async Task<IActionResult> Wrap(Task<BidStartSnapshot?> t)
        {
            var res = await t;
            return res is null ? new NotFoundObjectResult(new { message = "Game not found" }) : new OkObjectResult(res);
        }
    }
}
