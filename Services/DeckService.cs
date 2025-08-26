using SeepGame.Models;
using Microsoft.Extensions.Logging;

namespace SeepGame.Services
{
    public interface IDeckService
    {
        List<SeepCard> CreateStandardDeck();
        List<SeepCard> ShuffleDeck(List<SeepCard> deck, long seed, int handNumber = 1, int shuffleAttempt = 1);
        bool ValidateDeck(List<SeepCard> deck);
        int CalculateTotalPoints(IEnumerable<SeepCard> cards);
        SeepCard? FindCard(IEnumerable<SeepCard> deck, string suit, string rank);
    }

    public class DeckService : IDeckService
    {
        private readonly ILogger<DeckService> _logger;

        // Standard deck configuration
        private static readonly string[] Suits = { "Spades", "Hearts", "Diamonds", "Clubs" };
        private static readonly (string Rank, int Value)[] RankValues = {
            ("Ace", 1), ("2", 2), ("3", 3), ("4", 4), ("5", 5), ("6", 6),
            ("7", 7), ("8", 8), ("9", 9), ("10", 10), ("Jack", 11), ("Queen", 12), ("King", 13)
        };

        public DeckService(ILogger<DeckService> logger)
        {
            _logger = logger;
        }

        public List<SeepCard> CreateStandardDeck()
        {
            var deck = new List<SeepCard>();

            foreach (var suit in Suits)
            {
                foreach (var (rank, value) in RankValues)
                {
                    deck.Add(SeepCardFactory.CreateCard(suit, rank, value));
                }
            }

            _logger.LogDebug("Created standard 52-card deck");

            // Validate the deck has correct total points (should be 100)
            var totalPoints = CalculateTotalPoints(deck);
            if (totalPoints != 100)
            {
                _logger.LogWarning("Deck total points is {TotalPoints}, expected 100", totalPoints);
            }

            return deck;
        }

        public List<SeepCard> ShuffleDeck(List<SeepCard> deck, long seed, int handNumber = 1, int shuffleAttempt = 1)
        {
            if (deck == null || deck.Count == 0)
            {
                throw new ArgumentException("Deck cannot be null or empty", nameof(deck));
            }

            // Create deterministic seed for reproducible shuffles
            var combinedSeed = seed + (handNumber * 1000L) + (shuffleAttempt * 100L);
            var random = new Random((int)(combinedSeed % int.MaxValue));

            _logger.LogDebug("Shuffling deck with seed {Seed}, hand {Hand}, attempt {Attempt}",
                seed, handNumber, shuffleAttempt);

            // Create a copy to avoid modifying the original
            var shuffledDeck = new List<SeepCard>(deck);

            // Fisher-Yates shuffle algorithm
            for (int i = shuffledDeck.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (shuffledDeck[i], shuffledDeck[j]) = (shuffledDeck[j], shuffledDeck[i]);
            }

            return shuffledDeck;
        }

        public bool ValidateDeck(List<SeepCard> deck)
        {
            if (deck == null || deck.Count != 52)
            {
                _logger.LogWarning("Invalid deck size: {Count}", deck?.Count ?? 0);
                return false;
            }

            // Check for duplicates
            var uniqueCards = deck
                .GroupBy(c => $"{c.Suit}-{c.Rank}")
                .Where(g => g.Count() > 1)
                .ToList();

            if (uniqueCards.Any())
            {
                _logger.LogWarning("Found duplicate cards in deck: {Duplicates}",
                    string.Join(", ", uniqueCards.Select(g => g.Key)));
                return false;
            }

            // Validate total points
            var totalPoints = CalculateTotalPoints(deck);
            if (totalPoints != 100)
            {
                _logger.LogWarning("Deck total points is {TotalPoints}, expected 100", totalPoints);
                return false;
            }

            // Validate suit distribution
            foreach (var suit in Suits)
            {
                var suitCards = deck.Where(c => c.Suit.Equals(suit, StringComparison.OrdinalIgnoreCase)).ToList();
                if (suitCards.Count != 13)
                {
                    _logger.LogWarning("Invalid card count for suit {Suit}: {Count}", suit, suitCards.Count);
                    return false;
                }
            }

            return true;
        }

        public int CalculateTotalPoints(IEnumerable<SeepCard> cards)
        {
            return cards?.Sum(c => c.ScorePoints) ?? 0;
        }

        public SeepCard? FindCard(IEnumerable<SeepCard> deck, string suit, string rank)
        {
            return deck?.FirstOrDefault(c =>
                c.Suit.Equals(suit, StringComparison.OrdinalIgnoreCase) &&
                c.Rank.Equals(rank, StringComparison.OrdinalIgnoreCase));
        }
    }
}