// File: SeepGame/Controllers/ActionsController.cs
using Microsoft.AspNetCore.Mvc;
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;
using SeepGame.Services;

namespace SeepGame.Controllers
{
    [ApiController]
    [Route("api/games/{gameId:guid}/actions")]
    public class ActionsController : ControllerBase
    {
        private readonly IHandService _handService;
        private readonly IBotService _botService;
        private readonly IBidSnapshotStore _bidStore;

        public ActionsController(IHandService handService, IBotService botService, IBidSnapshotStore bidStore)
        {
            _handService = handService;
            _botService = botService;
            _bidStore = bidStore;
        }

        [HttpPost]
        [ProducesResponseType(typeof(PlayActionResult), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> Play([FromRoute] Guid gameId, [FromBody] PlayActionRequest request, CancellationToken ct)
        {
            try
            {
                // 1) Apply the human (bidder) action
                var res = await _handService.PlayAsync(gameId, request, ct);
                if (res is null) return NotFound(new { message = "No active hand for this game." });

                var snap = res.Snapshot;

                // 2) Bot cascade: while current turn is a bot, let it act
                var placed = await _bidStore.GetPlacedBidAsync(gameId, ct);
                var bid = await _bidStore.GetLatestAsync(gameId, ct);
                if (placed is null || bid is null) return Ok(res);

                int safety = 0;
                while (safety++ < 12) // prevent infinite loops
                {
                    var cur = await _handService.GetLatestAsync(gameId, ct);
                    if (cur is null) break;

                    var isBotArr = cur.IsBot ?? new bool[] { false, false, false, false };
                    int t = cur.TurnSeat;
                    if (t < 0 || t > 3 || t >= isBotArr.Length) break;
                    if (!isBotArr[t]) break;

                    var botMove = _botService.ChooseMove(cur, bid.BidderSeat, placed.Value);
                    if (botMove is null) break;

                    var botRes = await _handService.PlayAsync(gameId, botMove, ct);
                    if (botRes is null) break;

                    snap = botRes.Snapshot;

                    // 3) If chaal phase is complete now, top up to 11 cards per seat once, then stop cascade
                    if (snap.HandPhase == HandPhase.Partial &&
                        snap.ChaalCount != null &&
                        snap.ChaalCount.Length == 4 &&
                        snap.ChaalCount.All(c => c == 1))
                    {
                        var full = await (_handService as HandService)!.CompleteAfterChaalAsync(gameId, ct);
                        if (full is not null) snap = full;
                        break;
                    }
                }

                return Ok(new PlayActionResult { Snapshot = snap, Message = res.Message });
            }
            catch (ArgumentOutOfRangeException ex) { return BadRequest(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }
    }
}
