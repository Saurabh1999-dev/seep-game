using SeepGame.Models;
using Microsoft.Extensions.Logging;

namespace SeepGame.Services
{
    public interface ICaptureValidationService
    {
        bool CanCaptureCards(SeepCard handCard, IEnumerable<SeepCard> tableCards);
        bool CanFormHouse(SeepCard handCard, IEnumerable<SeepCard> tableCards, int bidValue);
        CaptureResult ValidateCapture(SeepCard handCard, IEnumerable<SeepCard> tableCards);
        HouseFormationResult ValidateHouseFormation(SeepCard handCard, IEnumerable<SeepCard> tableCards, int bidValue);
        IEnumerable<SeepCard[]> FindAllPossibleCaptures(SeepCard handCard, IEnumerable<SeepCard> tableCards);
    }

    public class CaptureValidationService : ICaptureValidationService
    {
        private readonly ILogger<CaptureValidationService> _logger;

        public CaptureValidationService(ILogger<CaptureValidationService> logger)
        {
            _logger = logger;
        }

        public bool CanCaptureCards(SeepCard handCard, IEnumerable<SeepCard> tableCards)
        {
            var result = ValidateCapture(handCard, tableCards);
            return result.IsValid;
        }

        public bool CanFormHouse(SeepCard handCard, IEnumerable<SeepCard> tableCards, int bidValue)
        {
            var result = ValidateHouseFormation(handCard, tableCards, bidValue);
            return result.IsValid;
        }

        public CaptureResult ValidateCapture(SeepCard handCard, IEnumerable<SeepCard> tableCards)
        {
            if (handCard == null)
            {
                return new CaptureResult { IsValid = false, Reason = "Hand card cannot be null" };
            }

            var tableCardsList = tableCards?.ToList() ?? new List<SeepCard>();
            if (!tableCardsList.Any())
            {
                return new CaptureResult { IsValid = false, Reason = "No table cards to capture" };
            }

            _logger.LogDebug("Validating capture: {HandCard} vs {TableCards}",
                handCard, string.Join(", ", tableCardsList));

            // Rule 1: Single card capture - Same rank
            if (tableCardsList.Count == 1)
            {
                var tableCard = tableCardsList[0];

                // Same rank capture (most common)
                if (handCard.Rank.Equals(tableCard.Rank, StringComparison.OrdinalIgnoreCase))
                {
                    return new CaptureResult
                    {
                        IsValid = true,
                        CaptureType = CaptureType.SameRank,
                        Reason = $"Same rank capture: {handCard.Rank}"
                    };
                }

                // Same value capture (when ranks differ but values match)
                if (handCard.CaptureValue == tableCard.CaptureValue)
                {
                    return new CaptureResult
                    {
                        IsValid = true,
                        CaptureType = CaptureType.SameValue,
                        Reason = $"Same value capture: {handCard.CaptureValue}"
                    };
                }
            }

            // Rule 2: Multiple card capture - Sum equals hand card value
            var totalValue = tableCardsList.Sum(c => c.CaptureValue);
            if (handCard.CaptureValue == totalValue && tableCardsList.Count > 1)
            {
                return new CaptureResult
                {
                    IsValid = true,
                    CaptureType = CaptureType.SumCapture,
                    Reason = $"Sum capture: {handCard.CaptureValue} = {string.Join(" + ", tableCardsList.Select(c => c.CaptureValue))}"
                };
            }

            // Rule 3: Check for partial combinations (advanced)
            var possibleCaptures = FindAllPossibleCaptures(handCard, tableCardsList);
            if (possibleCaptures.Any())
            {
                return new CaptureResult
                {
                    IsValid = true,
                    CaptureType = CaptureType.CombinationCapture,
                    Reason = "Valid combination capture found"
                };
            }

            return new CaptureResult
            {
                IsValid = false,
                Reason = $"No valid capture: {handCard.CaptureValue} vs [{string.Join(", ", tableCardsList.Select(c => c.CaptureValue))}]"
            };
        }

        public HouseFormationResult ValidateHouseFormation(SeepCard handCard, IEnumerable<SeepCard> tableCards, int bidValue)
        {
            if (handCard == null)
            {
                return new HouseFormationResult { IsValid = false, Reason = "Hand card cannot be null" };
            }

            var tableCardsList = tableCards?.ToList() ?? new List<SeepCard>();
            if (!tableCardsList.Any())
            {
                return new HouseFormationResult { IsValid = false, Reason = "No table cards for house formation" };
            }

            if (bidValue < 9 || bidValue > 13)
            {
                return new HouseFormationResult { IsValid = false, Reason = "Invalid bid value for house formation" };
            }

            _logger.LogDebug("Validating house formation: {HandCard} + {TableCards} = {BidValue}",
                handCard, string.Join(", ", tableCardsList), bidValue);

            var totalValue = handCard.CaptureValue + tableCardsList.Sum(c => c.CaptureValue);

            if (totalValue == bidValue)
            {
                return new HouseFormationResult
                {
                    IsValid = true,
                    HouseValue = bidValue,
                    Reason = $"Valid house: {handCard.CaptureValue} + {string.Join(" + ", tableCardsList.Select(c => c.CaptureValue))} = {bidValue}"
                };
            }

            return new HouseFormationResult
            {
                IsValid = false,
                Reason = $"House sum mismatch: {totalValue} ≠ {bidValue}"
            };
        }

        public IEnumerable<SeepCard[]> FindAllPossibleCaptures(SeepCard handCard, IEnumerable<SeepCard> tableCards)
        {
            var tableCardsList = tableCards?.ToList() ?? new List<SeepCard>();
            var possibleCaptures = new List<SeepCard[]>();

            if (!tableCardsList.Any()) return possibleCaptures;

            // Single card captures
            foreach (var tableCard in tableCardsList)
            {
                if (handCard.Rank.Equals(tableCard.Rank, StringComparison.OrdinalIgnoreCase) ||
                    handCard.CaptureValue == tableCard.CaptureValue)
                {
                    possibleCaptures.Add(new[] { tableCard });
                }
            }

            // Multi-card combinations that sum to hand card value
            var combinations = GetCombinations(tableCardsList, 2, tableCardsList.Count);
            foreach (var combo in combinations)
            {
                if (combo.Sum(c => c.CaptureValue) == handCard.CaptureValue)
                {
                    possibleCaptures.Add(combo.ToArray());
                }
            }

            return possibleCaptures;
        }

        private IEnumerable<IEnumerable<SeepCard>> GetCombinations(List<SeepCard> cards, int minLength, int maxLength)
        {
            var combinations = new List<IEnumerable<SeepCard>>();

            for (int length = minLength; length <= Math.Min(maxLength, cards.Count); length++)
            {
                combinations.AddRange(GetCombinationsOfLength(cards, length));
            }

            return combinations;
        }

        private IEnumerable<IEnumerable<SeepCard>> GetCombinationsOfLength(List<SeepCard> cards, int length)
        {
            if (length == 1)
            {
                return cards.Select(c => new[] { c });
            }

            return GetCombinationsOfLength(cards, length - 1)
                .SelectMany(t => cards.Where(c => cards.IndexOf(c) > cards.IndexOf(t.Last())),
                           (t, c) => t.Concat(new[] { c }));
        }
    }

    // Result types
    public class CaptureResult
    {
        public bool IsValid { get; set; }
        public CaptureType CaptureType { get; set; }
        public string Reason { get; set; } = "";
    }

    public class HouseFormationResult
    {
        public bool IsValid { get; set; }
        public int HouseValue { get; set; }
        public string Reason { get; set; } = "";
    }

    public enum CaptureType
    {
        None,
        SameRank,
        SameValue,
        SumCapture,
        CombinationCapture
    }
}