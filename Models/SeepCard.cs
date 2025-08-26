using System.ComponentModel.DataAnnotations;

namespace SeepGame.Models
{
    /// <summary>
    /// Represents a playing card in the Seep game with proper scoring values
    /// </summary>
    public class SeepCard
    {
        public string Suit { get; set; } = "";
        public string Rank { get; set; } = "";
        public int CaptureValue { get; set; }  // Value used for captures (1-13)
        public int ScorePoints { get; set; }   // Points awarded when captured

        // Computed properties
        public bool IsSpade => Suit.Equals("Spades", StringComparison.OrdinalIgnoreCase);
        public bool IsAce => Rank.Equals("Ace", StringComparison.OrdinalIgnoreCase);
        public bool IsTenOfDiamonds => Rank.Equals("10") && Suit.Equals("Diamonds", StringComparison.OrdinalIgnoreCase);
        public bool IsPointCard => ScorePoints > 0;

        public override string ToString() => $"{Rank} of {Suit}";
    }

    /// <summary>
    /// Static factory for creating Seep cards with correct values
    /// </summary>
    public static class SeepCardFactory
    {
        public static SeepCard CreateCard(string suit, string rank, int captureValue)
        {
            var scorePoints = CalculateScorePoints(suit, rank, captureValue);

            return new SeepCard
            {
                Suit = suit,
                Rank = rank,
                CaptureValue = captureValue,
                ScorePoints = scorePoints
            };
        }

        private static int CalculateScorePoints(string suit, string rank, int captureValue)
        {
            // Seep scoring rules:
            // - All Spades cards: points equal to capture value (1-13)
            // - Aces of other suits: 1 point each
            // - Ten of Diamonds: 6 points
            // - All other cards: 0 points

            if (suit.Equals("Spades", StringComparison.OrdinalIgnoreCase))
            {
                return captureValue; // Spades are worth their capture value in points
            }

            if (rank.Equals("Ace", StringComparison.OrdinalIgnoreCase))
            {
                return 1; // All aces worth 1 point
            }

            if (rank.Equals("10") && suit.Equals("Diamonds", StringComparison.OrdinalIgnoreCase))
            {
                return 6; // Ten of Diamonds special value
            }

            return 0; // All other cards worth 0 points
        }
    }
}