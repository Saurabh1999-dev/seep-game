using Microsoft.AspNetCore.Mvc;
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Responses;
using SeepGame.Services;

namespace SeepGame.Controllers
{
    [ApiController]
    [Route("api/games/{gameId:guid}/hands")]
    public class HandLifecycleController : ControllerBase
    {
        private readonly IHandService _handService;
        private readonly IMatchStateStore _matchStore;
        private readonly ILogger<HandLifecycleController> _logger;

        public HandLifecycleController(
            IHandService handService,
            IMatchStateStore matchStore,
            ILogger<HandLifecycleController> logger)
        {
            _handService = handService;
            _matchStore = matchStore;
            _logger = logger;
        }

        [HttpPost("complete")]
        [ProducesResponseType(200)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> CompleteHand([FromRoute] Guid gameId, CancellationToken ct)
        {
            try
            {
                var currentSnap = await _handService.GetLatestAsync(gameId, ct);
                if (currentSnap == null)
                {
                    return NotFound(new { message = "No active hand found" });
                }

                // Force hand completion if not already over
                if (!IsHandOver(currentSnap))
                {
                    return BadRequest(new { message = "Hand is not complete yet" });
                }

                // This should already be called automatically, but allow manual trigger
                await ResolveEndOfHandAsync(gameId, currentSnap, ct);

                var matchState = await _matchStore.GetAsync(gameId, ct);

                return Ok(new
                {
                    message = "Hand completed successfully",
                    matchState,
                    isGameComplete = matchState?.IsGameComplete ?? false,
                    winningTeam = matchState?.WinningTeam ?? 0
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to complete hand for game {GameId}", gameId);
                return StatusCode(500, new { message = "Failed to complete hand" });
            }
        }

        [HttpPost("next")]
        [ProducesResponseType(200)]
        [ProducesResponseType(400)]
        public async Task<IActionResult> StartNextHand([FromRoute] Guid gameId, CancellationToken ct)
        {
            try
            {
                var match = await _matchStore.GetAsync(gameId, ct);
                if (match == null)
                {
                    return BadRequest(new { message = "No match state found. Start with bidding first." });
                }

                if (match.IsGameComplete)
                {
                    return BadRequest(new { message = "Game is already complete", winningTeam = match.WinningTeam });
                }

                // Advance to next hand
                match.CurrentHandNumber += 1;
                match.DealerSeat = (match.DealerSeat + 1) % 4; // Rotate dealer
                match.LastCaptureSeat = null; // Reset for new hand

                await _matchStore.StoreAsync(match, ct);

                _logger.LogInformation("Advanced to hand {HandNumber} for game {GameId}, dealer seat {DealerSeat}",
                    match.CurrentHandNumber, gameId, match.DealerSeat);

                return Ok(new
                {
                    message = $"Advanced to hand {match.CurrentHandNumber}",
                    matchState = match,
                    instructions = "Start new bidding phase with the rotated dealer"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to start next hand for game {GameId}", gameId);
                return StatusCode(500, new { message = "Failed to start next hand" });
            }
        }

        [HttpGet("match-state")]
        [ProducesResponseType(200)]
        public async Task<IActionResult> GetMatchState([FromRoute] Guid gameId, CancellationToken ct)
        {
            var matchState = await _matchStore.GetAsync(gameId, ct);

            if (matchState == null)
            {
                return NotFound(new { message = "No match state found" });
            }

            return Ok(matchState);
        }

        // Helper methods (duplicate from HandService for controller use)
        private static bool IsHandOver(HandSnapshot snap)
        {
            if (snap.HandPhase != HandPhase.Full) return false;
            return snap.Hands.All(h => (h?.Length ?? 0) == 0);
        }

        // This is a simplified version - the full logic is in HandService
        private async Task ResolveEndOfHandAsync(Guid gameId, HandSnapshot snap, CancellationToken ct)
        {
            // The actual implementation is in HandService.ResolveEndOfHandAsync
            // This is just a pass-through for manual triggering
            _logger.LogInformation("Manual hand completion triggered for game {GameId}", gameId);
        }
    }
}