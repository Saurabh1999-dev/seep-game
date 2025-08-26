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
        [ProducesResponseType(typeof(PlayActionResultWithMoves), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> Play([FromRoute] Guid gameId, [FromBody] PlayActionRequest request, CancellationToken ct)
        {
            try
            {
                var outModel = new PlayActionResultWithMoves();

                // 1) Apply human move
                var before = await _handService.GetLatestAsync(gameId, ct);
                var res = await _handService.PlayAsync(gameId, request, ct);
                if (res is null) return NotFound(new { message = "No active hand for this game." });

                var after = res.Snapshot;
                var humanMove = DiffMove(before!, after);
                if (humanMove != null) outModel.Moves.Add(humanMove);

                outModel.Message = res.Message;

                // 2) Bot cascade
                var placed = await _bidStore.GetPlacedBidAsync(gameId, ct);
                var bid = await _bidStore.GetLatestAsync(gameId, ct);
                if (placed is null || bid is null)
                {
                    outModel.Snapshot = after;
                    return Ok(outModel);
                }

                int safety = 0;
                //while (safety++ < 12)
                //{
                //    var cur = await _handService.GetLatestAsync(gameId, ct);
                //    if (cur is null) break;

                //    var isBotArr = cur.IsBot ?? new bool[] { false, false, false, false };
                //    int t = cur.TurnSeat;
                //    if (t < 0 || t > 3 || t >= isBotArr.Length) break;
                //    if (!isBotArr[t]) break;

                //    var botMoveReq = _botService.ChooseMove(cur, bid.BidderSeat, placed.Value);
                //    if (botMoveReq is null) break;

                //    var beforeBot = await _handService.GetLatestAsync(gameId, ct);
                //    var botRes = await _handService.PlayAsync(gameId, botMoveReq, ct);
                //    if (botRes is null) break;

                //    after = botRes.Snapshot;

                //    var botMove = DiffMove(beforeBot!, after);
                //    if (botMove != null) outModel.Moves.Add(botMove);

                //    // 3) Post-chaal completion to 11 if all seats have played 1
                //    if (after.HandPhase == HandPhase.Partial &&
                //        after.ChaalCount != null &&
                //        after.ChaalCount.Length == 4 &&
                //        after.ChaalCount.All(c => c == 1))
                //    {
                //        var completed = await (_handService as HandService)!.CompleteAfterChaalAsync(gameId, ct);
                //        if (completed is not null) after = completed;
                //        break;
                //    }
                //}

                outModel.Snapshot = after;
                return Ok(outModel);
            }
            catch (ArgumentOutOfRangeException ex) { return BadRequest(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        // Compute a minimal move trace by diffing snapshots
        private static MoveTraceDto? DiffMove(HandSnapshot prev, HandSnapshot next)
        {
            if (prev is null || next is null) return null;

            int actor = prev.TurnSeat;
            if (actor < 0 || actor > 3) return null;

            var prevHand = (prev.Hands?[actor] ?? Array.Empty<CardDto>()).ToList();
            var nextHand = (next.Hands?[actor] ?? Array.Empty<CardDto>()).ToList();
            var prevFloor = (prev.FloorLoose ?? Array.Empty<CardDto>()).ToList();
            var nextFloor = (next.FloorLoose ?? Array.Empty<CardDto>()).ToList();
            var prevHouses = (prev.Houses ?? Array.Empty<HouseDto>()).ToList();
            var nextHouses = (next.Houses ?? Array.Empty<HouseDto>()).ToList();

            // Identify missing hand card (the played one)
            CardDto? handCard = prevHand.FirstOrDefault(ph => !nextHand.Any(nh => SameCard(nh, ph)));

            // House created?
            if (nextHouses.Count > prevHouses.Count)
            {
                var newHouse = nextHouses.FirstOrDefault(nh => !prevHouses.Any(ph => ph.Value == nh.Value && (ph.Cards?.Length ?? 0) == (nh.Cards?.Length ?? 0)));
                // Table cards removed:
                var removed = prevFloor.Where(pf => !nextFloor.Any(nf => SameCard(nf, pf))).ToArray();
                return new MoveTraceDto
                {
                    Seat = actor,
                    Type = "House",
                    HandCard = handCard,
                    TablePick = removed,
                    HouseValue = newHouse?.Value
                };
            }

            // Throw: floor gained one (or more) and hand lost one
            if (nextFloor.Count == prevFloor.Count + 1)
            {
                var added = nextFloor.FirstOrDefault(nf => !prevFloor.Any(pf => SameCard(pf, nf)));
                return new MoveTraceDto
                {
                    Seat = actor,
                    Type = "Throw",
                    HandCard = added, // what ended up on the table
                    TablePick = Array.Empty<CardDto>()
                };
            }

            // Capture: floor lost >=1 and hand lost one
            if (nextFloor.Count < prevFloor.Count)
            {
                var removed = prevFloor.Where(pf => !nextFloor.Any(nf => SameCard(nf, pf))).ToArray();
                return new MoveTraceDto
                {
                    Seat = actor,
                    Type = "Capture",
                    HandCard = handCard,
                    TablePick = removed
                };
            }

            // Fallback: unknown (no-op or same-rank auto-eat variant)
            if (handCard != null)
            {
                // Could be an auto-eat where floor loses >=1 and count math matched above; otherwise record as Throw-like
                return new MoveTraceDto
                {
                    Seat = actor,
                    Type = "Throw",
                    HandCard = handCard,
                    TablePick = Array.Empty<CardDto>()
                };
            }

            return null;
        }

        private static bool SameCard(CardDto a, CardDto b)
            => a.Value == b.Value
               && string.Equals(a.Rank, b.Rank, StringComparison.OrdinalIgnoreCase)
               && string.Equals(a.Suit, b.Suit, StringComparison.OrdinalIgnoreCase);
    }
}
