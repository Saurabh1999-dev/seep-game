using SeepGame.Models;
using SeepGame.Contracts.Responses;

namespace SeepGame.Services
{
    /// <summary>
    /// Utility methods for card operations and conversions
    /// </summary>
    public static class CardUtilities
    {
        /// <summary>
        /// Convert SeepCard to CardDto for API responses
        /// </summary>
        public static CardDto ToCardDto(this SeepCard card)
        {
            return new CardDto
            {
                Suit = card.Suit,
                Rank = card.Rank,
                Value = card.CaptureValue // Use capture value for client
            };
        }

        /// <summary>
        /// Convert CardDto to SeepCard for internal processing
        /// </summary>
        public static SeepCard ToSeepCard(this CardDto cardDto)
        {
            return SeepCardFactory.CreateCard(cardDto.Suit, cardDto.Rank, cardDto.Value);
        }

        /// <summary>
        /// Convert collection of SeepCards to CardDtos
        /// </summary>
        public static CardDto[] ToCardDtoArray(this IEnumerable<SeepCard> cards)
        {
            return cards?.Select(c => c.ToCardDto()).ToArray() ?? Array.Empty<CardDto>();
        }

        /// <summary>
        /// Convert collection of CardDtos to SeepCards
        /// </summary>
        public static SeepCard[] ToSeepCardArray(this IEnumerable<CardDto> cards)
        {
            return cards?.Select(c => c.ToSeepCard()).ToArray() ?? Array.Empty<SeepCard>();
        }

        /// <summary>
        /// Check if cards can be captured with the given hand card
        /// </summary>
        public static bool CanCapture(SeepCard handCard, IEnumerable<SeepCard> tableCards)
        {
            if (handCard == null || tableCards == null) return false;

            var tableCardsList = tableCards.ToList();
            if (!tableCardsList.Any()) return false;

            // Single card capture (same rank or same value)
            if (tableCardsList.Count == 1)
            {
                var tableCard = tableCardsList[0];
                return handCard.Rank.Equals(tableCard.Rank, StringComparison.OrdinalIgnoreCase) ||
                       handCard.CaptureValue == tableCard.CaptureValue;
            }

            // Multiple card capture (sum equals hand card value)
            var totalValue = tableCardsList.Sum(c => c.CaptureValue);
            return handCard.CaptureValue == totalValue;
        }

        /// <summary>
        /// Check if cards can form a house with the given bid value
        /// </summary>
        public static bool CanFormHouse(SeepCard handCard, IEnumerable<SeepCard> tableCards, int bidValue)
        {
            if (handCard == null || tableCards == null) return false;

            var tableCardsList = tableCards.ToList();
            if (!tableCardsList.Any()) return false;

            var totalValue = handCard.CaptureValue + tableCardsList.Sum(c => c.CaptureValue);
            return totalValue == bidValue;
        }

        /// <summary>
        /// Calculate points for captured cards
        /// </summary>
        public static int CalculatePoints(IEnumerable<SeepCard> cards)
        {
            return cards?.Sum(c => c.ScorePoints) ?? 0;
        }

        /// <summary>
        /// Get all point-carrying cards from a collection
        /// </summary>
        public static IEnumerable<SeepCard> GetPointCards(IEnumerable<SeepCard> cards)
        {
            return cards?.Where(c => c.IsPointCard) ?? Enumerable.Empty<SeepCard>();
        }

        /// <summary>
        /// Check if a sweep occurred (all table cards captured)
        /// </summary>
        public static bool IsSweep(IEnumerable<SeepCard> capturedCards, IEnumerable<SeepCard> allTableCards)
        {
            var captured = capturedCards?.ToList() ?? new List<SeepCard>();
            var table = allTableCards?.ToList() ?? new List<SeepCard>();

            return captured.Count > 0 && captured.Count == table.Count;
        }
    }
}