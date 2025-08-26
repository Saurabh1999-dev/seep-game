using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;
using Microsoft.Extensions.Logging;
using SeepGame.Models;

namespace SeepGame.Services
{
    public class BidService : IBidService
    {
        private readonly IGameRepository _gameRepo;
        private readonly IBidSnapshotStore _bidStore;
        private readonly ILogger<BidService> _logger;
        private readonly IDeckService _deckService;

        public BidService(
            IGameRepository gameRepo,
            IBidSnapshotStore bidStore,
            ILogger<BidService> logger,
            IDeckService deckService)
        {
            _gameRepo = gameRepo;
            _bidStore = bidStore;
            _logger = logger;
            _deckService = deckService;
        }

        public async Task<BidStartSnapshot?> StartBidAsync(Guid gameId, StartBidRequest request, CancellationToken ct)
        {
            try
            {
                var game = await _gameRepo.GetAsync(gameId, ct);
                if (game == null) return null;
                var last = await _bidStore.GetLatestAsync(gameId, ct);
                var handNumber = 1;
                var dealerSeat = 3;
                var bidderSeat = GetNextSeat(dealerSeat);
                var attempt = (last?.HandNumber == handNumber ? (last.ShuffleAttempt + 1) : 1);
                var deck = CreateShuffledDeck(game.Seed, handNumber, attempt);
                var bidderCards = deck.Take(4).ToArray();
                var tableCards = deck.Skip(4).Take(4).ToArray();

                var snapshot = new BidStartSnapshot
                {
                    GameId = gameId,
                    HandNumber = handNumber,
                    DealerSeat = dealerSeat,
                    BidderSeat = bidderSeat,
                    BidderCards = bidderCards.Select(MapToCardDto).ToArray(),
                    FloorFaceDown = tableCards.Select(c => c.CaptureValue).ToArray(),
                    ShuffleSeed = game.Seed,
                    ShuffleAttempt = attempt,
                    Salt = GenerateSalt(),
                    CreatedAt = DateTime.UtcNow
                };

                await _bidStore.StoreAsync(snapshot, ct);
                return snapshot;
            }
            catch
            {
                throw;
            }
        }

        public async Task<BidStartSnapshot?> ReshuffleAsync(Guid gameId, CancellationToken ct)
        {
            try
            {
                // Get current bid state
                var currentBid = await _bidStore.GetLatestAsync(gameId, ct);
                if (currentBid == null)
                {
                    _logger.LogWarning("No bid state found for game {GameId} reshuffle", gameId);
                    return null;
                }

                _logger.LogInformation("Reshuffling for game {GameId}, attempt {Attempt}",
                    gameId, currentBid.ShuffleAttempt + 1);

                // Get game for seed
                var game = await _gameRepo.GetAsync(gameId, ct);
                if (game == null) return null;

                // Create new shuffle with incremented attempt
                var shuffleAttempt = currentBid.ShuffleAttempt + 1;
                var deck = CreateShuffledDeck(game.Seed, currentBid.HandNumber, shuffleAttempt);

                // Deal new cards
                var bidderCards = deck.Take(4).ToArray();
                var tableCards = deck.Skip(4).Take(4).ToArray();

                // Create new snapshot with same seats but new cards
                var snapshot = new BidStartSnapshot
                {
                    GameId = gameId,
                    HandNumber = currentBid.HandNumber,
                    DealerSeat = currentBid.DealerSeat,
                    BidderSeat = currentBid.BidderSeat,
                    BidderCards = bidderCards.Select(MapToCardDto).ToArray(),
                    FloorFaceDown = tableCards.Select(c => c.CaptureValue).ToArray(),
                    ShuffleSeed = game.Seed,
                    ShuffleAttempt = shuffleAttempt,
                    Salt = GenerateSalt(),
                    CreatedAt = DateTime.UtcNow
                };

                // Store new snapshot
                await _bidStore.StoreAsync(snapshot, ct);

                return snapshot;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to reshuffle game {GameId}", gameId);
                throw;
            }
        }

        public async Task<PlaceBidResult?> PlaceBidAsync(Guid gameId, PlaceBidRequest request, CancellationToken ct)
        {
            try
            {
                // Get current bid state (preview snapshot)
                var bidState = await _bidStore.GetLatestAsync(gameId, ct);
                if (bidState == null)
                {
                    _logger.LogWarning("No bid state found for game {GameId}", gameId);
                    return null; // Controller returns 404
                }

                // 1) Validate bid range
                if (request.Value < 9 || request.Value > 13)
                {
                    throw new ArgumentOutOfRangeException(nameof(request.Value),
                        "Bid must be between 9 and 13 (inclusive).");
                }


                var hasExactlyBid = bidState.BidderCards.Any(c => c.Value == request.Value);
                if (!hasExactlyBid)
                {
                    var previewVals = string.Join(",", bidState.BidderCards.Select(c => c.Value));
                    var reason =
                       $"At least one card in you hand must equal {request.Value}.";
                    throw new InvalidOperationException($"Invalid bid: {reason}");
                }

                _logger.LogInformation("Placing bid {BidValue} for game {GameId}", request.Value, gameId);
                var game = await _gameRepo.GetAsync(gameId, ct);
                if (game == null)
                {
                    _logger.LogWarning("Game {GameId} not found when placing bid", gameId);
                    return null;
                }
                var deck = CreateShuffledDeck(game.Seed, bidState.HandNumber, bidState.ShuffleAttempt);
                var tableCards = deck.Skip(4).Take(4).ToArray();

                var result = new PlaceBidResult
                {
                    GameId = gameId,
                    HandNumber = bidState.HandNumber,
                    DealerSeat = bidState.DealerSeat,
                    BidderSeat = bidState.BidderSeat,
                    Value = request.Value,
                    PlacedAt = DateTime.UtcNow,
                    TableCards = tableCards.Select(MapToCardDto).ToArray()
                };

                await _bidStore.StorePlacedBidAsync(gameId, result, ct);

                _logger.LogInformation("Bid {BidValue} placed successfully for game {GameId}", request.Value, gameId);
                return result;
            }
            catch (ArgumentOutOfRangeException ex)
            {
                _logger.LogWarning(ex, "Bad bid value for game {GameId}", gameId);
                throw;
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Invalid bid conditions for game {GameId}", gameId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to place bid for game {GameId}", gameId);
                throw; // Controller maps to 500
            }
        }

        #region Private Helper Methods

        private static int GetRandomSeat()
        {
            return Random.Shared.Next(0, 4);
        }

        private static int GetNextSeat(int currentSeat)
        {
            return (currentSeat + 1) % 4;
        }

        private static long GenerateSalt()
        {
            var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);
            ulong u = BitConverter.ToUInt64(bytes, 0);
            return (long)(u & 0x7FFFFFFFFFFFFFFF);
        }

        private List<SeepCard> CreateShuffledDeck(long seed, int handNumber, int shuffleAttempt = 1)
        {
            var deck = _deckService.CreateStandardDeck();
            return _deckService.ShuffleDeck(deck, seed, handNumber, shuffleAttempt);
        }
        private static CardDto MapToCardDto(SeepCard card)
        {
            return card.ToCardDto();
        }

        #endregion
    }

    // Internal card representation
    //internal class SeepCard
    //{
    //    public string Suit { get; set; } = "";
    //    public string Rank { get; set; } = "";
    //    public int Value { get; set; }
    //}
}
