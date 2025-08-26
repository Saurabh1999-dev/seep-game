using SeepGame.Models;
using SeepGame.Contracts.Responses;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace SeepGame.Services
{
    public interface IPlayerScoreTrackingService
    {
        Task StorePlayerCaptureAsync(Guid gameId, int playerSeat, IEnumerable<SeepCard> capturedCards, CancellationToken ct);
        Task StoreSweepAsync(Guid gameId, int playerSeat, SweepResult sweep, CancellationToken ct);
        Task<PlayerGameData?> GetPlayerDataAsync(Guid gameId, int playerSeat, CancellationToken ct);
        Task<GameScoreSnapshot> GetGameScoreAsync(Guid gameId, CancellationToken ct);
        Task<PartnershipScore> CalculateCurrentScoreAsync(Guid gameId, CancellationToken ct);
        Task ResetGameScoreAsync(Guid gameId, CancellationToken ct);
    }

    public class PlayerScoreTrackingService : IPlayerScoreTrackingService
    {
        private readonly IScoringService _scoringService;
        private readonly ILogger<PlayerScoreTrackingService> _logger;

        // In-memory storage - could be replaced with database persistence
        private static readonly ConcurrentDictionary<Guid, Dictionary<int, PlayerGameData>> _gameData = new();

        public PlayerScoreTrackingService(IScoringService scoringService, ILogger<PlayerScoreTrackingService> logger)
        {
            _scoringService = scoringService;
            _logger = logger;
        }

        public Task StorePlayerCaptureAsync(Guid gameId, int playerSeat, IEnumerable<SeepCard> capturedCards, CancellationToken ct)
        {
            var cards = capturedCards?.ToList() ?? new List<SeepCard>();
            if (!cards.Any()) return Task.CompletedTask;

            var gameData = _gameData.GetOrAdd(gameId, _ => new Dictionary<int, PlayerGameData>());
            var playerData = GetOrCreatePlayerData(gameData, playerSeat);

            playerData.CapturedCards.AddRange(cards);
            playerData.LastCaptureTime = DateTime.UtcNow;

            _logger.LogDebug("Stored {CardCount} captured cards for player {PlayerSeat} in game {GameId}",
                cards.Count, playerSeat, gameId);

            return Task.CompletedTask;
        }

        public Task StoreSweepAsync(Guid gameId, int playerSeat, SweepResult sweep, CancellationToken ct)
        {
            if (sweep?.IsSweep != true) return Task.CompletedTask;

            var gameData = _gameData.GetOrAdd(gameId, _ => new Dictionary<int, PlayerGameData>());
            var playerData = GetOrCreatePlayerData(gameData, playerSeat);

            playerData.Sweeps.Add(sweep);

            _logger.LogInformation("Stored {SweepType} sweep for player {PlayerSeat} in game {GameId}, bonus: {Bonus}",
                sweep.SweepType, playerSeat, gameId, sweep.BonusPoints);

            return Task.CompletedTask;
        }

        public Task<PlayerGameData?> GetPlayerDataAsync(Guid gameId, int playerSeat, CancellationToken ct)
        {
            if (_gameData.TryGetValue(gameId, out var gameData) &&
                gameData.TryGetValue(playerSeat, out var playerData))
            {
                return Task.FromResult<PlayerGameData?>(playerData);
            }

            return Task.FromResult<PlayerGameData?>(null);
        }

        public async Task<GameScoreSnapshot> GetGameScoreAsync(Guid gameId, CancellationToken ct)
        {
            var playerScores = new Dictionary<int, ScoreCalculationResult>();

            for (int seat = 0; seat < 4; seat++)
            {
                var playerData = await GetPlayerDataAsync(gameId, seat, ct);
                if (playerData != null)
                {
                    var score = _scoringService.CalculateHandScore(playerData.CapturedCards, playerData.Sweeps);
                    playerScores[seat] = score;
                }
                else
                {
                    playerScores[seat] = new ScoreCalculationResult();
                }
            }

            // Calculate partnership scores (0+2 vs 1+3)
            var team1Score = CombineScores(playerScores[0], playerScores[0]);
            var team2Score = CombineScores(playerScores[0], playerScores[0]);
            var partnershipScore = _scoringService.CalculatePartnershipScore(team1Score, team2Score);

            return new GameScoreSnapshot
            {
                GameId = gameId,
                PlayerScores = playerScores,
                PartnershipScore = partnershipScore,
                LastUpdated = DateTime.UtcNow
            };
        }

        public async Task<PartnershipScore> CalculateCurrentScoreAsync(Guid gameId, CancellationToken ct)
        {
            var gameScore = await GetGameScoreAsync(gameId, ct);
            return gameScore.PartnershipScore;
        }

        public Task ResetGameScoreAsync(Guid gameId, CancellationToken ct)
        {
            _gameData.TryRemove(gameId, out _);
            _logger.LogInformation("Reset score tracking for game {GameId}", gameId);
            return Task.CompletedTask;
        }

        private static PlayerGameData GetOrCreatePlayerData(Dictionary<int, PlayerGameData> gameData, int playerSeat)
        {
            if (!gameData.TryGetValue(playerSeat, out var playerData))
            {
                playerData = new PlayerGameData
                {
                    PlayerSeat = playerSeat,
                    CapturedCards = new List<SeepCard>(),
                    Sweeps = new List<SweepResult>()
                };
                gameData[playerSeat] = playerData;
            }
            return playerData;
        }

        private static ScoreCalculationResult CombineScores(ScoreCalculationResult score1, ScoreCalculationResult score2)
        {
            return new ScoreCalculationResult
            {
                CardPoints = score1.CardPoints + score2.CardPoints,
                SweepBonus = score1.SweepBonus + score2.SweepBonus,
                MajorityBonus = score1.MajorityBonus + score2.MajorityBonus,
                LastCaptureBonus = score1.LastCaptureBonus + score2.LastCaptureBonus,
                TotalScore = score1.TotalScore + score2.TotalScore,
                CapturedCardCount = score1.CapturedCardCount + score2.CapturedCardCount,
                SweepCount = score1.SweepCount + score2.SweepCount
            };
        }
    }

    // Data types
    public class PlayerGameData
    {
        public int PlayerSeat { get; set; }
        public List<SeepCard> CapturedCards { get; set; } = new();
        public List<SweepResult> Sweeps { get; set; } = new();
        public DateTime LastCaptureTime { get; set; }
    }

    public class GameScoreSnapshot
    {
        public Guid GameId { get; set; }
        public Dictionary<int, ScoreCalculationResult> PlayerScores { get; set; } = new();
        public PartnershipScore PartnershipScore { get; set; } = new();
        public DateTime LastUpdated { get; set; }
    }
}