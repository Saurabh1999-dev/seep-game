using Microsoft.AspNetCore.Mvc;
using SeepGame.Services;

namespace SeepGame.Controllers
{
    [ApiController]
    [Route("api/games/{gameId:guid}/score")]
    public class ScoreController : ControllerBase
    {
        private readonly IPlayerScoreTrackingService _scoreTracker;
        private readonly IScoringService _scoringService;

        public ScoreController(IPlayerScoreTrackingService scoreTracker, IScoringService scoringService)
        {
            _scoreTracker = scoreTracker;
            _scoringService = scoringService;
        }

        [HttpGet]
        [ProducesResponseType(200)]
        public async Task<IActionResult> GetCurrentScore([FromRoute] Guid gameId, CancellationToken ct)
        {
            var gameScore = await _scoreTracker.GetGameScoreAsync(gameId, ct);
            return Ok(gameScore);
        }

        [HttpGet("partnership")]
        [ProducesResponseType(200)]
        public async Task<IActionResult> GetPartnershipScore([FromRoute] Guid gameId, CancellationToken ct)
        {
            var partnershipScore = await _scoreTracker.CalculateCurrentScoreAsync(gameId, ct);
            return Ok(partnershipScore);
        }

        [HttpGet("player/{seat:int}")]
        [ProducesResponseType(200)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> GetPlayerScore([FromRoute] Guid gameId, [FromRoute] int seat, CancellationToken ct)
        {
            var playerData = await _scoreTracker.GetPlayerDataAsync(gameId, seat, ct);
            if (playerData == null)
            {
                return NotFound(new { message = "Player data not found" });
            }

            var score = _scoringService.CalculateHandScore(playerData.CapturedCards, playerData.Sweeps);
            var breakdown = _scoringService.GetDetailedScoreBreakdown(playerData.CapturedCards, playerData.Sweeps);

            return Ok(new { score, breakdown });
        }

        [HttpPost("reset")]
        [ProducesResponseType(200)]
        public async Task<IActionResult> ResetScore([FromRoute] Guid gameId, CancellationToken ct)
        {
            await _scoreTracker.ResetGameScoreAsync(gameId, ct);
            return Ok(new { message = "Score reset successfully" });
        }
    }
}