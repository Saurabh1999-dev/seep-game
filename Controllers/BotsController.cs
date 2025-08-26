using Microsoft.AspNetCore.Mvc;
using SeepGame.Services;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Interfaces;

namespace SeepGame.Controllers
{
    [ApiController]
    [Route("api/games/{gameId:guid}/bots")]
    public class BotsController : ControllerBase
    {
        private readonly IHandService _handService;
        private readonly IBotService _botService;
        private readonly ILogger<BotsController> _logger;

        public BotsController(
            IHandService handService,
            IBotService botService,
            ILogger<BotsController> logger)
        {
            _handService = handService;
            _botService = botService;
            _logger = logger;
        }

        [HttpPost("act")]
        [ProducesResponseType(200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> BotAct([FromRoute] Guid gameId, CancellationToken ct)
        {
            try
            {
                // Get current game state
                var currentSnap = await _handService.GetLatestAsync(gameId, ct);
                if (currentSnap == null)
                {
                    return NotFound(new { message = "No active hand found" });
                }

                var currentSeat = currentSnap.TurnSeat;
                var isBot = currentSnap.IsBot?[currentSeat] ?? false;

                if (!isBot)
                {
                    return BadRequest(new { message = $"Seat {currentSeat} is not a bot player" });
                }

                _logger.LogInformation("Bot {BotSeat} taking turn in game {GameId}", currentSeat, gameId);

                // Get bot's move decision
                var botMove = await _botService.SelectMoveAsync(gameId, currentSnap, currentSeat, ct);
                if (botMove == null)
                {
                    return BadRequest(new { message = "Bot could not determine a valid move" });
                }

                // Execute the bot's move
                var result = await _handService.PlayAsync(gameId, botMove, ct);
                if (result?.Snapshot == null)
                {
                    return BadRequest(new { message = "Failed to execute bot move" });
                }

                var personality = _botService.GetBotPersonality(currentSeat);

                _logger.LogInformation("Bot {BotSeat} ({BotName}) played {ActionType}: {Card}",
                    currentSeat, personality.Name, botMove.Type,
                    $"{botMove.Card.Rank} of {botMove.Card.Suit}");

                return Ok(result.Snapshot);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to execute bot action for game {GameId}", gameId);
                return StatusCode(500, new { message = "Bot action failed" });
            }
        }

        [HttpGet("personality/{seat:int}")]
        [ProducesResponseType(200)]
        [ProducesResponseType(400)]
        public IActionResult GetBotPersonality([FromRoute] int seat)
        {
            if (seat < 0 || seat > 3)
            {
                return BadRequest(new { message = "Seat must be between 0 and 3" });
            }

            var personality = _botService.GetBotPersonality(seat);
            return Ok(personality);
        }
    }
}