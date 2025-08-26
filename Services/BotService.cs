using SeepGame.Models;
using SeepGame.Contracts.Responses;
using SeepGame.Contracts.Requests;
using Microsoft.Extensions.Logging;
using SeepGame.Contracts.Interfaces;

namespace SeepGame.Services
{
    public interface IBotService
    {
        Task<int> SelectBidValueAsync(IEnumerable<SeepCard> bidderCards, int minBid = 9, int maxBid = 13);
        Task<PlayActionRequest?> SelectMoveAsync(Guid gameId, HandSnapshot gameState, int botSeat, CancellationToken ct);
        BotPersonality GetBotPersonality(int seat);
    }

    public class BotService : IBotService
    {
        private readonly ICaptureValidationService _captureValidator;
        private readonly IHouseManagementService _houseManager;
        private readonly IBidSnapshotStore _bidStore;
        private readonly ILogger<BotService> _logger;
        private readonly Random _random;

        // Bot personalities for each seat
        private static readonly Dictionary<int, BotPersonality> _personalities = new()
        {
            { 1, new BotPersonality { Name = "Aggressive Annie", Aggressiveness = 0.8f, RiskTolerance = 0.7f, HouseFocus = 0.6f } },
            { 2, new BotPersonality { Name = "Cautious Carl", Aggressiveness = 0.3f, RiskTolerance = 0.2f, HouseFocus = 0.9f } },
            { 3, new BotPersonality { Name = "Balanced Bob", Aggressiveness = 0.5f, RiskTolerance = 0.5f, HouseFocus = 0.5f } }
        };

        public BotService(
            ICaptureValidationService captureValidator,
            IHouseManagementService houseManager,
            IBidSnapshotStore bidStore,
            ILogger<BotService> logger)
        {
            _captureValidator = captureValidator;
            _houseManager = houseManager;
            _bidStore = bidStore;
            _logger = logger;
            _random = new Random();
        }

        public Task<int> SelectBidValueAsync(IEnumerable<SeepCard> bidderCards, int minBid = 9, int maxBid = 13)
        {
            var cards = bidderCards?.ToList() ?? new List<SeepCard>();

            _logger.LogDebug("Bot selecting bid from cards: {Cards}", string.Join(", ", cards));

            // Find the highest card value we have
            var maxCardValue = cards.Any() ? cards.Max(c => c.CaptureValue) : 0;

            // Basic bidding strategy
            int selectedBid;

            if (maxCardValue >= 12) // King or Queen
            {
                selectedBid = Math.Min(maxBid, maxCardValue + 1); // Bid slightly higher than our best card
            }
            else if (maxCardValue >= 10) // 10 or Jack
            {
                selectedBid = Math.Max(minBid, maxCardValue); // Bid our card value
            }
            else if (maxCardValue >= 9) // 9
            {
                selectedBid = minBid; // Conservative bid
            }
            else
            {
                // Should not happen in valid Seep (must have 9+ to bid), but handle gracefully
                selectedBid = minBid;
            }

            // Clamp to valid range
            selectedBid = Math.Max(minBid, Math.Min(maxBid, selectedBid));

            _logger.LogInformation("Bot selected bid {BidValue} with max card value {MaxCard}", selectedBid, maxCardValue);

            return Task.FromResult(selectedBid);
        }

        public async Task<PlayActionRequest?> SelectMoveAsync(Guid gameId, HandSnapshot gameState, int botSeat, CancellationToken ct)
        {
            try
            {
                var botHand = gameState.Hands[botSeat].ToSeepCardArray();
                var tableCards = gameState.FloorLoose.ToSeepCardArray();
                var houses = gameState.Houses;
                var personality = GetBotPersonality(botSeat);

                _logger.LogDebug("Bot {Seat} ({Name}) selecting move from {HandSize} cards",
                    botSeat, personality.Name, botHand.Length);

                // Get bid information for house strategies
                var placedBid = await _bidStore.GetPlacedBidAsync(gameId, ct);
                var bidValue = placedBid?.Value ?? 10;

                // Prioritized move selection
                var selectedMove =
                    await TryHouseCapture(botSeat, botHand, houses) ??
                    await TryBestCapture(botSeat, botHand, tableCards, personality) ??
                    await TryCreateHouse(botSeat, botHand, tableCards, bidValue, personality) ??
                    await SelectBestThrow(botSeat, botHand, tableCards, personality);

                if (selectedMove != null)
                {
                    _logger.LogInformation("Bot {Seat} selected {ActionType}: {Card} {Description}",
                        botSeat, selectedMove.Type,
                        $"{selectedMove.Card.Rank} of {selectedMove.Card.Suit}",
                        GetMoveDescription(selectedMove));
                }

                return selectedMove;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to select move for bot {BotSeat}", botSeat);
                return null;
            }
        }

        public BotPersonality GetBotPersonality(int seat)
        {
            return _personalities.TryGetValue(seat, out var personality) ? personality :
                   new BotPersonality { Name = $"Bot {seat}", Aggressiveness = 0.5f, RiskTolerance = 0.5f, HouseFocus = 0.5f };
        }

        #region Private Move Selection Methods

        private async Task<PlayActionRequest?> TryHouseCapture(int botSeat, SeepCard[] botHand, HouseDto[] houses)
        {
            // Try to capture own houses first (highest priority)
            var ownHouses = _houseManager.GetPlayerHouses(houses, botSeat);

            foreach (var house in ownHouses)
            {
                var matchingCard = botHand.FirstOrDefault(c => c.CaptureValue == house.Value);
                if (matchingCard != null)
                {
                    _logger.LogDebug("Bot {Seat} can capture own house of value {HouseValue}", botSeat, house.Value);

                    return new PlayActionRequest
                    {
                        Type = "Capture",
                        Seat = botSeat,
                        Card = matchingCard.ToCardDto(),
                        TablePick = null // House capture doesn't need table pick specified
                    };
                }
            }

            return null;
        }

        private async Task<PlayActionRequest?> TryBestCapture(int botSeat, SeepCard[] botHand, SeepCard[] tableCards, BotPersonality personality)
        {
            var bestCapture = FindBestCapture(botHand, tableCards, personality);

            if (bestCapture != null)
            {
                
                return new PlayActionRequest
                {
                    Type = "Capture",
                    Seat = botSeat,
                    Card = bestCapture.HandCard.ToCardDto(),
                    TablePick = bestCapture.TableCards.Select(c => c.ToCardDto()).ToArray()
                };
            }

            return null;
        }

        private async Task<PlayActionRequest?> TryCreateHouse(int botSeat, SeepCard[] botHand, SeepCard[] tableCards, int bidValue, BotPersonality personality)
        {
            // Only create houses if personality favors it and we have the opportunity
            if (personality.HouseFocus < 0.3f) return null;

            var bestHouse = FindBestHouse(botHand, tableCards, bidValue, personality);

            if (bestHouse != null)
            {
                return new PlayActionRequest
                {
                    Type = "House",
                    Seat = botSeat,
                    Card = bestHouse.HandCard.ToCardDto(),
                    TablePick = bestHouse.TableCards.Select(c => c.ToCardDto()).ToArray()
                };
            }

            return null;
        }

        private async Task<PlayActionRequest?> SelectBestThrow(int botSeat, SeepCard[] botHand, SeepCard[] tableCards, BotPersonality personality)
        {
            // When we must throw, select the least valuable card that doesn't help opponents
            var throwCard = SelectSafestThrow(botHand, tableCards, personality);

            _logger.LogDebug("Bot {Seat} throwing {Card} (no better options)",
                botSeat, throwCard);

            return new PlayActionRequest
            {
                Type = "Throw",
                Seat = botSeat,
                Card = throwCard.ToCardDto(),
                TablePick = null
            };
        }

        #endregion

        #region Strategy Helper Methods

        private CaptureOption? FindBestCapture(SeepCard[] hand, SeepCard[] table, BotPersonality personality)
        {
            var captures = new List<CaptureOption>();

            foreach (var handCard in hand)
            {
                // Find all possible captures for this hand card
                var possibleCaptures = _captureValidator.FindAllPossibleCaptures(handCard, table);

                foreach (var captureSet in possibleCaptures)
                {
                    if (_captureValidator.CanCaptureCards(handCard, captureSet))
                    {
                        var points = handCard.ScorePoints + captureSet.Sum(c => c.ScorePoints);
                        var cardCount = 1 + captureSet.Length;

                        captures.Add(new CaptureOption
                        {
                            HandCard = handCard,
                            TableCards = captureSet,
                            Points = points,
                            CardCount = cardCount,
                            Score = CalculateCaptureScore(points, cardCount, personality)
                        });
                    }
                }
            }

            // Return the highest scoring capture
            return captures.OrderByDescending(c => c.Score).FirstOrDefault();
        }

        private HouseOption? FindBestHouse(SeepCard[] hand, SeepCard[] table, int bidValue, BotPersonality personality)
        {
            var houses = new List<HouseOption>();

            foreach (var handCard in hand)
            {
                // Ensure combinations yield arrays to avoid repeated ToArray calls
                var combinations = GetTableCardCombinations(table);

                foreach (var combo in combinations)
                {
                    // Convert to array once
                    var comboArr = combo as SeepCard[] ?? combo.ToArray();

                    // CreateHouse expects SeepCard[]
                    var result = _houseManager.CreateHouse(handCard, comboArr, bidValue, 0);
                    if (result.IsValid)
                    {
                        var points = handCard.ScorePoints + comboArr.Sum(c => c.ScorePoints);
                        var safety = CalculateHouseSafety(bidValue, table, personality);

                        houses.Add(new HouseOption
                        {
                            HandCard = handCard,
                            TableCards = comboArr, // already an array
                            Points = points,
                            Safety = safety,
                            Score = CalculateHouseScore(points, safety, personality)
                        });
                    }
                }
            }

            return houses.OrderByDescending(h => h.Score).FirstOrDefault();
        }

        private SeepCard SelectSafestThrow(SeepCard[] hand, SeepCard[] table, BotPersonality personality)
        {
            // Prefer to throw cards that:
            // 1. Have low point value
            // 2. Don't create easy captures for opponents
            // 3. Match personality (aggressive throws higher, cautious throws lower)

            var candidates = hand.OrderBy(c => c.ScorePoints)
                                .ThenBy(c => CountPotentialOpponentCaptures(c, table))
                                .ToList();

            // Personality adjustment
            if (personality.RiskTolerance > 0.6f)
            {
                // Risk-tolerant bots might throw medium value cards
                return candidates.Skip(Math.Min(1, candidates.Count - 1)).FirstOrDefault() ?? candidates.First();
            }
            else
            {
                // Cautious bots throw the safest (lowest value) card
                return candidates.First();
            }
        }

        private float CalculateCaptureScore(int points, int cardCount, BotPersonality personality)
        {
            float baseScore = points * 2 + cardCount; // FIXED: Explicitly declare as float

            // Personality adjustments
            if (personality.Aggressiveness > 0.6f)
            {
                baseScore *= 1.2f; // Now this works fine
            }

            return baseScore;
        }


        private float CalculateHouseScore(int points, float safety, BotPersonality personality)
        {
            var baseScore = points + (safety * 10);

            // Personality adjustments
            baseScore *= personality.HouseFocus; // House-focused bots prefer houses

            return baseScore;
        }

        private float CalculateHouseSafety(int houseValue, SeepCard[] table, BotPersonality personality)
        {
            // Higher house values are generally safer (harder for opponents to capture)
            var baseSafety = houseValue / 13.0f;

            // Adjust based on what opponents might have
            // (This is simplified - could be more sophisticated)
            return baseSafety;
        }

        private int CountPotentialOpponentCaptures(SeepCard throwCard, SeepCard[] table)
        {
            // Count how many ways opponents could capture this card
            // Simple heuristic: cards that match table cards are dangerous to throw
            return table.Count(t => t.CaptureValue == throwCard.CaptureValue ||
                                  t.Rank.Equals(throwCard.Rank, StringComparison.OrdinalIgnoreCase));
        }

        private IEnumerable<IEnumerable<SeepCard>> GetTableCardCombinations(SeepCard[] table)
        {
            // Generate all possible combinations of table cards for house building
            var combinations = new List<IEnumerable<SeepCard>>();

            // Single cards
            foreach (var card in table)
            {
                combinations.Add(new[] { card });
            }

            // Pairs (for efficiency, limit to reasonable combinations)
            for (int i = 0; i < table.Length - 1; i++)
            {
                for (int j = i + 1; j < table.Length; j++)
                {
                    combinations.Add(new[] { table[i], table[j] });
                }
            }

            // Could add triplets for very thorough analysis, but pairs are usually sufficient

            return combinations;
        }

        private string GetMoveDescription(PlayActionRequest move)
        {
            return move.Type switch
            {
                "Capture" => $"capturing {(move.TablePick?.Length ?? 0)} card(s)",
                "House" => $"creating house with {(move.TablePick?.Length ?? 0)} table card(s)",
                "Throw" => "throwing to table",
                _ => ""
            };
        }

        #endregion
    }

    // Helper classes
    public class BotPersonality
    {
        public string Name { get; set; } = "";
        public float Aggressiveness { get; set; } = 0.5f; // 0-1, how likely to take risks
        public float RiskTolerance { get; set; } = 0.5f; // 0-1, willingness to make risky moves
        public float HouseFocus { get; set; } = 0.5f; // 0-1, preference for building houses
    }

    public class CaptureOption
    {
        public SeepCard HandCard { get; set; } = new();
        public SeepCard[] TableCards { get; set; } = Array.Empty<SeepCard>();
        public int Points { get; set; }
        public int CardCount { get; set; }
        public float Score { get; set; }
    }

    public class HouseOption
    {
        public SeepCard HandCard { get; set; } = new();
        public SeepCard[] TableCards { get; set; } = Array.Empty<SeepCard>();
        public int Points { get; set; }
        public float Safety { get; set; }
        public float Score { get; set; }
    }
}
