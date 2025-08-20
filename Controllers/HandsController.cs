using Microsoft.AspNetCore.Mvc;
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;
using SeepGame.Services;

namespace SeepGame.Controllers
{
    [ApiController]
    [Route("api/games/{gameId:guid}/hands")]
    public class HandsController : ControllerBase
    {
        private readonly IHandService _handService;

        public HandsController(IHandService handService) => _handService = handService;

        [HttpPost("start-after-bid")]
        [ProducesResponseType(typeof(HandSnapshot), 200)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> StartAfterBid([FromRoute] Guid gameId, CancellationToken ct)
        {
            var snapshot = await _handService.StartAfterBidAsync(gameId, ct);
            if (snapshot is null) return NotFound(new { message = "Bid state or game not found" });
            return Ok(snapshot);
        }

        //[HttpPost("complete-after-partial")]
        //[ProducesResponseType(typeof(HandSnapshot), 200)]
        //[ProducesResponseType(404)]
        //public async Task<IActionResult> CompleteAfterPartial([FromRoute] Guid gameId, CancellationToken ct)
        //{
        //    var snapshot = await _handService.CompleteAfterPartialAsync(gameId, ct);
        //    if (snapshot is null) return NotFound(new { message = "Cannot complete dealing yet." });
        //    return Ok(snapshot);
        //}

        //[HttpPost("complete-after-chaal")]
        //[ProducesResponseType(typeof(HandSnapshot), 200)]
        //[ProducesResponseType(404)]
        //public async Task<IActionResult> CompleteAfterChaal([FromRoute] Guid gameId, CancellationToken ct)
        //{
        //    var snapshot = await _handService.CompleteAfterChaalAsync(gameId, ct);
        //    if (snapshot is null) return NotFound(new { message = "Cannot complete dealing yet." });
        //    return Ok(snapshot);
        //}

        [HttpGet("latest")]
        [ProducesResponseType(typeof(HandSnapshot), 200)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> Latest([FromRoute] Guid gameId, CancellationToken ct)
        {
            var snap = await _handService.GetLatestAsync(gameId, ct);
            if (snap is null) return NotFound(new { message = "No hand found for this game" });
            return Ok(snap);
        }
    }
}
