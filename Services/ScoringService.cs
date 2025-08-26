using SeepGame.Models;
using SeepGame.Contracts.Responses;
using Microsoft.Extensions.Logging;

namespace SeepGame.Services
{
    public interface IScoringService
    {
        ScoreCalculationResult CalculateHandScore(IEnumerable<SeepCard> capturedCards, IEnumerable<SweepResult> sweeps);
        PartnershipScore CalculatePartnershipScore(ScoreCalculationResult team1Score, ScoreCalculationResult team2Score);
        GameCompletionResult CheckGameCompletion(PartnershipScore currentScore, int targetLead = 100);
        int CalculateCardPoints(IEnumerable<SeepCard> cards);
        int CalculateSweepBonus(IEnumerable<SweepResult> sweeps);
        bool HasMajorityCards(IEnumerable<SeepCard> capturedCards, int totalCardsInGame = 52);
        ScoreBreakdown GetDetailedScoreBreakdown(IEnumerable<SeepCard> capturedCards, IEnumerable<SweepResult> sweeps);
    }

    public class ScoringService : IScoringService
    {
        private readonly ILogger<ScoringService> _logger;

        public ScoringService(ILogger<ScoringService> logger)
        {
            _logger = logger;
        }

        public ScoreCalculationResult CalculateHandScore(IEnumerable<SeepCard> capturedCards, IEnumerable<SweepResult> sweeps)
        {
            var cards = capturedCards?.ToList() ?? new List<SeepCard>();
            var sweepsList = sweeps?.ToList() ?? new List<SweepResult>();

            _logger.LogDebug("Calculating score for {CardCount} captured cards and {SweepCount} sweeps",
                cards.Count, sweepsList.Count);

            // Calculate points from captured cards
            var cardPoints = CalculateCardPoints(cards);

            // Calculate sweep bonus
            var sweepBonus = CalculateSweepBonus(sweepsList);

            // Check for majority cards bonus (more than 26 cards = 3 points)
            var majorityBonus = HasMajorityCards(cards) ? 3 : 0;

            // Calculate last capture bonus (if applicable)
            var lastCaptureBonus = 0; // Will be set externally when last capture is detected

            var totalScore = cardPoints + sweepBonus + majorityBonus + lastCaptureBonus;

            var result = new ScoreCalculationResult
            {
                CardPoints = cardPoints,
                SweepBonus = sweepBonus,
                MajorityBonus = majorityBonus,
                LastCaptureBonus = lastCaptureBonus,
                TotalScore = totalScore,
                CapturedCardCount = cards.Count,
                SweepCount = sweepsList.Count(s => s.IsSweep)
            };

            _logger.LogInformation("Score calculated: {TotalScore} points (Cards: {CardPoints}, Sweeps: {SweepBonus}, Majority: {MajorityBonus})",
                totalScore, cardPoints, sweepBonus, majorityBonus);

            return result;
        }

        public PartnershipScore CalculatePartnershipScore(ScoreCalculationResult team1Score, ScoreCalculationResult team2Score)
        {
            var team1Total = team1Score?.TotalScore ?? 0;
            var team2Total = team2Score?.TotalScore ?? 0;
            var scoreDifference = Math.Abs(team1Total - team2Total);

            var winningTeam = team1Total > team2Total ? 1 : (team2Total > team1Total ? 2 : 0);

            _logger.LogInformation("Partnership score: Team 1: {Team1Score}, Team 2: {Team2Score}, Leader: Team {WinningTeam}",
                team1Total, team2Total, winningTeam == 0 ? "Tie" : winningTeam.ToString());

            return new PartnershipScore
            {
                Team1Score = team1Score ?? new ScoreCalculationResult(),
                Team2Score = team2Score ?? new ScoreCalculationResult(),
                Team1Total = team1Total,
                Team2Total = team2Total,
                ScoreDifference = scoreDifference,
                WinningTeam = winningTeam,
                IsTie = winningTeam == 0
            };
        }

        public GameCompletionResult CheckGameCompletion(PartnershipScore currentScore, int targetLead = 100)
        {
            var isComplete = currentScore.ScoreDifference >= targetLead;
            var winningTeam = isComplete ? currentScore.WinningTeam : 0;

            if (isComplete)
            {
                _logger.LogInformation("Game completed! Team {WinningTeam} wins with {Lead} point lead",
                    winningTeam, currentScore.ScoreDifference);
            }

            return new GameCompletionResult
            {
                IsGameComplete = isComplete,
                WinningTeam = winningTeam,
                FinalScore = currentScore,
                WinningMargin = isComplete ? currentScore.ScoreDifference : 0
            };
        }

        public int CalculateCardPoints(IEnumerable<SeepCard> cards)
        {
            if (cards == null) return 0;

            var totalPoints = cards.Sum(c => c.ScorePoints);

            _logger.LogDebug("Card points calculation: {Points} from {CardCount} cards", totalPoints, cards.Count());

            return totalPoints;
        }

        public int CalculateSweepBonus(IEnumerable<SweepResult> sweeps)
        {
            if (sweeps == null) return 0;

            var totalBonus = sweeps.Where(s => s.IsSweep).Sum(s => s.BonusPoints);

            _logger.LogDebug("Sweep bonus calculation: {Bonus} from {SweepCount} sweeps",
                totalBonus, sweeps.Count(s => s.IsSweep));

            return totalBonus;
        }

        public bool HasMajorityCards(IEnumerable<SeepCard> capturedCards, int totalCardsInGame = 52)
        {
            var capturedCount = capturedCards?.Count() ?? 0;
            var hasMajority = capturedCount > (totalCardsInGame / 2);

            _logger.LogDebug("Majority check: {CapturedCount}/{TotalCards} = {HasMajority}",
                capturedCount, totalCardsInGame, hasMajority);

            return hasMajority;
        }

        public ScoreBreakdown GetDetailedScoreBreakdown(IEnumerable<SeepCard> capturedCards, IEnumerable<SweepResult> sweeps)
        {
            var cards = capturedCards?.ToList() ?? new List<SeepCard>();
            var sweepsList = sweeps?.ToList() ?? new List<SweepResult>();

            // Categorize captured cards
            var spadeCards = cards.Where(c => c.IsSpade).ToList();
            var aceCards = cards.Where(c => c.IsAce && !c.IsSpade).ToList();
            var tenOfDiamonds = cards.Where(c => c.IsTenOfDiamonds).ToList();
            var nonPointCards = cards.Where(c => c.ScorePoints == 0).ToList();

            // Calculate individual point categories
            var spadePoints = spadeCards.Sum(c => c.ScorePoints);
            var acePoints = aceCards.Sum(c => c.ScorePoints);
            var tenDiamondsPoints = tenOfDiamonds.Sum(c => c.ScorePoints);

            return new ScoreBreakdown
            {
                SpadeCards = spadeCards.ToArray(),
                SpadePoints = spadePoints,
                AceCards = aceCards.ToArray(),
                AcePoints = acePoints,
                TenOfDiamondsCards = tenOfDiamonds.ToArray(),
                TenOfDiamondsPoints = tenDiamondsPoints,
                NonPointCards = nonPointCards.ToArray(),
                TotalCardPoints = spadePoints + acePoints + tenDiamondsPoints,
                SweepResults = sweepsList.ToArray(),
                TotalSweepBonus = CalculateSweepBonus(sweepsList),
                MajorityBonus = HasMajorityCards(cards) ? 3 : 0,
                GrandTotal = spadePoints + acePoints + tenDiamondsPoints + CalculateSweepBonus(sweepsList) + (HasMajorityCards(cards) ? 3 : 0)
            };
        }
    }

    // Result types
    public class ScoreCalculationResult
    {
        public int CardPoints { get; set; }
        public int SweepBonus { get; set; }
        public int MajorityBonus { get; set; }
        public int LastCaptureBonus { get; set; }
        public int TotalScore { get; set; }
        public int CapturedCardCount { get; set; }
        public int SweepCount { get; set; }
    }

    public class PartnershipScore
    {
        public ScoreCalculationResult Team1Score { get; set; } = new();
        public ScoreCalculationResult Team2Score { get; set; } = new();
        public int Team1Total { get; set; }
        public int Team2Total { get; set; }
        public int ScoreDifference { get; set; }
        public int WinningTeam { get; set; } // 1, 2, or 0 for tie
        public bool IsTie { get; set; }
    }

    public class GameCompletionResult
    {
        public bool IsGameComplete { get; set; }
        public int WinningTeam { get; set; }
        public PartnershipScore FinalScore { get; set; } = new();
        public int WinningMargin { get; set; }
    }

    public class ScoreBreakdown
    {
        public SeepCard[] SpadeCards { get; set; } = Array.Empty<SeepCard>();
        public int SpadePoints { get; set; }
        public SeepCard[] AceCards { get; set; } = Array.Empty<SeepCard>();
        public int AcePoints { get; set; }
        public SeepCard[] TenOfDiamondsCards { get; set; } = Array.Empty<SeepCard>();
        public int TenOfDiamondsPoints { get; set; }
        public SeepCard[] NonPointCards { get; set; } = Array.Empty<SeepCard>();
        public int TotalCardPoints { get; set; }
        public SweepResult[] SweepResults { get; set; } = Array.Empty<SweepResult>();
        public int TotalSweepBonus { get; set; }
        public int MajorityBonus { get; set; }
        public int GrandTotal { get; set; }
    }
}