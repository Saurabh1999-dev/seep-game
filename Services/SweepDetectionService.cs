using SeepGame.Models;
using SeepGame.Contracts.Responses;
using Microsoft.Extensions.Logging;

namespace SeepGame.Services
{
    public interface ISweepDetectionService
    {
        SweepResult CheckForSweep(IEnumerable<SeepCard> capturedCards, IEnumerable<SeepCard> allTableCards, bool isFirstPlay, bool isLastPlay);
        int CalculateSweepBonus(SweepType sweepType);
    }

    public class SweepDetectionService : ISweepDetectionService
    {
        private readonly ILogger<SweepDetectionService> _logger;

        public SweepDetectionService(ILogger<SweepDetectionService> logger)
        {
            _logger = logger;
        }

        public SweepResult CheckForSweep(IEnumerable<SeepCard> capturedCards, IEnumerable<SeepCard> allTableCards, bool isFirstPlay, bool isLastPlay)
        {
            var captured = capturedCards?.ToList() ?? new List<SeepCard>();
            var table = allTableCards?.ToList() ?? new List<SeepCard>();

            _logger.LogDebug("Checking sweep: captured {CapturedCount}, table {TableCount}, first: {IsFirst}, last: {IsLast}",
                captured.Count, table.Count, isFirstPlay, isLastPlay);

            // No sweep if no cards captured or table was already empty
            if (!captured.Any() || !table.Any())
            {
                return new SweepResult { IsSweep = false, SweepType = SweepType.None };
            }

            // Sweep occurs when all table cards are captured in one move
            bool isSweep = captured.Count == table.Count;

            if (!isSweep)
            {
                return new SweepResult { IsSweep = false, SweepType = SweepType.None };
            }

            // Determine sweep type based on game context
            SweepType sweepType;
            int bonusPoints;

            if (isLastPlay)
            {
                // Last play sweeps don't count for bonus
                sweepType = SweepType.LastPlay;
                bonusPoints = 0;
                _logger.LogInformation("Last play sweep detected - no bonus points");
            }
            else if (isFirstPlay)
            {
                // First play sweeps get reduced bonus
                sweepType = SweepType.FirstPlay;
                bonusPoints = 25;
                _logger.LogInformation("First play sweep detected - 25 bonus points");
            }
            else
            {
                // Normal sweeps get full bonus
                sweepType = SweepType.Normal;
                bonusPoints = 50;
                _logger.LogInformation("Normal sweep detected - 50 bonus points");
            }

            return new SweepResult
            {
                IsSweep = true,
                SweepType = sweepType,
                BonusPoints = bonusPoints,
                CapturedCards = captured.ToArray()
            };
        }

        public int CalculateSweepBonus(SweepType sweepType)
        {
            return sweepType switch
            {
                SweepType.Normal => 50,
                SweepType.FirstPlay => 25,
                SweepType.LastPlay => 0,
                _ => 0
            };
        }
    }

    // Result types
    public class SweepResult
    {
        public bool IsSweep { get; set; }
        public SweepType SweepType { get; set; }
        public int BonusPoints { get; set; }
        public SeepCard[] CapturedCards { get; set; } = Array.Empty<SeepCard>();
    }

    public enum SweepType
    {
        None,
        Normal,
        FirstPlay,
        LastPlay
    }
}