// File: SeepGame/Controllers/BotsController.cs
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Responses;
using SeepGame.Services;

namespace SeepGame.Controllers
{
    [ApiController]
    [Route("api/games/{gameId:guid}/bots")]
    public class BotsController : ControllerBase
    {
        private readonly IHandService _hands;
        private readonly IBidSnapshotStore _bidStore;
        private readonly IBotService _bot;

        public BotsController(IHandService hands, IBidSnapshotStore bidStore, IBotService bot)
        {
            _hands = hands;
            _bidStore = bidStore;
            _bot = bot;
        }

        [HttpPost("act")]
        [ProducesResponseType(typeof(HandSnapshot), 200)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> Act([FromRoute] Guid gameId, CancellationToken ct)
        {
            var snap = await _hands.GetLatestAsync(gameId, ct);
            if (snap is null) return NotFound();

            if (snap.IsBot == null || snap.IsBot.Length < 4 || !snap.IsBot[snap.TurnSeat])
                return Ok(snap);

            var placed = await _bidStore.GetPlacedBidAsync(gameId, ct);
            var latest = await _bidStore.GetLatestAsync(gameId, ct);
            if (placed is null || latest is null) return Ok(snap);

            var move = _bot.ChooseMove(snap, latest.BidderSeat, placed.Value);
            if (move is null) return Ok(snap);

            var result = await _hands.PlayAsync(gameId, move, ct);
            var after = result?.Snapshot ?? snap;

            // If partial chaal phase is complete, top up to 11 per seat
            if (after.HandPhase == HandPhase.Partial &&
                after.ChaalCount != null &&
                after.ChaalCount.Length == 4 &&
                after.ChaalCount.All(c => c == 1))
            {
                after = await (_hands as HandService)!.CompleteAfterChaalAsync(gameId, ct) ?? after;
            }

            return Ok(after);
        }
    }
}
