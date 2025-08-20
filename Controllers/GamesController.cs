using Microsoft.AspNetCore.Mvc;
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;

namespace SeepGame.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class GamesController : ControllerBase
    {
        private readonly IGameService _service;

        public GamesController(IGameService service) => _service = service;

        // POST api/games
        [HttpPost]
        [ProducesResponseType(typeof(GameResponse), StatusCodes.Status201Created)]
        public async Task<IActionResult> Create([FromBody] CreateGameRequest request, CancellationToken ct)
        {
            var result = await _service.CreateAsync(request, ct);
            return CreatedAtAction(nameof(GetById), new { id = result.GameId }, result);
        }

        // GET api/games/{id}
        [HttpGet("{id:guid}")]
        [ProducesResponseType(typeof(GameResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct)
        {
            var result = await _service.GetAsync(id, ct);
            if (result is null) return NotFound(new { message = "Game not found" });
            return Ok(result);
        }

        // GET api/games?skip=0&take=20
        [HttpGet]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        public async Task<IActionResult> List([FromQuery] int? skip, [FromQuery] int? take, CancellationToken ct)
        {
            int s = Math.Max(0, skip ?? 0);
            int t = Math.Clamp(take ?? 20, 1, 100);

            var (items, total) = await _service.ListAsync(s, t, ct);
            return Ok(new { total, skip = s, take = t, items });
        }

        // DELETE api/games/{id}
        [HttpDelete("{id:guid}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Delete([FromRoute] Guid id, CancellationToken ct)
        {
            var ok = await _service.DeleteAsync(id, ct);
            return ok ? NoContent() : NotFound(new { message = "Game not found" });
        }
    }
}
