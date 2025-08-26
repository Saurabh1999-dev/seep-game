using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;
using SeepGame.Entities;
using Microsoft.Extensions.Logging;

namespace SeepGame.Services
{
    public class GameService : IGameService
    {
        private readonly IGameRepository _repository;
        private readonly ILogger<GameService> _logger;

        public GameService(IGameRepository repository, ILogger<GameService> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<GameResponse> CreateAsync(CreateGameRequest request, CancellationToken ct)
        {
            try
            {
                // Validate request
                var rulesVersion = request?.RulesVersion ?? 1;
                if (rulesVersion < 1 || rulesVersion > 10)
                {
                    throw new ArgumentOutOfRangeException(nameof(rulesVersion),
                        "Rules version must be between 1 and 10");
                }

                // Generate cryptographically secure seed for game randomization
                var seed = GenerateGameSeed();

                _logger.LogInformation("Creating new game with rules version {RulesVersion} and seed {Seed}",
                    rulesVersion, seed);

                // Create game record
                var gameRecord = await _repository.CreateAsync(rulesVersion, seed, ct);

                // Convert to response
                var response = new GameResponse
                {
                    GameId = gameRecord.Id,
                    RulesVersion = gameRecord.RulesVersion,
                    Seed = gameRecord.Seed,
                    CreatedAt = gameRecord.CreatedAt
                };

                _logger.LogInformation("Successfully created game {GameId}", gameRecord.Id);
                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create game with rules version {RulesVersion}",
                    request?.RulesVersion);
                throw;
            }
        }

        public async Task<GameResponse?> GetAsync(Guid gameId, CancellationToken ct)
        {
            try
            {
                if (gameId == Guid.Empty)
                {
                    throw new ArgumentException("Game ID cannot be empty", nameof(gameId));
                }

                _logger.LogDebug("Retrieving game {GameId}", gameId);

                var gameRecord = await _repository.GetAsync(gameId, ct);
                if (gameRecord == null)
                {
                    _logger.LogWarning("Game {GameId} not found", gameId);
                    return null;
                }

                var response = new GameResponse
                {
                    GameId = gameRecord.Id,
                    RulesVersion = gameRecord.RulesVersion,
                    Seed = gameRecord.Seed,
                    CreatedAt = gameRecord.CreatedAt
                };

                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve game {GameId}", gameId);
                throw;
            }
        }

        public async Task<(IReadOnlyList<GameResponse> Items, int Total)> ListAsync(
            int skip, int take, CancellationToken ct)
        {
            try
            {
                // Validate pagination parameters
                if (skip < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(skip), "Skip must be non-negative");
                }
                if (take < 1 || take > 100)
                {
                    throw new ArgumentOutOfRangeException(nameof(take), "Take must be between 1 and 100");
                }

                _logger.LogDebug("Listing games with skip={Skip}, take={Take}", skip, take);

                var (gameRecords, total) = await _repository.ListAsync(skip, take, ct);

                var gameResponses = gameRecords.Select(g => new GameResponse
                {
                    GameId = g.Id,
                    RulesVersion = g.RulesVersion,
                    Seed = g.Seed,
                    CreatedAt = g.CreatedAt
                }).ToList();

                _logger.LogDebug("Retrieved {Count} games out of {Total} total", gameResponses.Count, total);

                return (gameResponses, total);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to list games with skip={Skip}, take={Take}", skip, take);
                throw;
            }
        }

        public async Task<bool> DeleteAsync(Guid gameId, CancellationToken ct)
        {
            try
            {
                if (gameId == Guid.Empty)
                {
                    throw new ArgumentException("Game ID cannot be empty", nameof(gameId));
                }

                _logger.LogInformation("Deleting game {GameId}", gameId);

                // Check if game exists first
                var existingGame = await _repository.GetAsync(gameId, ct);
                if (existingGame == null)
                {
                    _logger.LogWarning("Game {GameId} not found for deletion", gameId);
                    return false;
                }

                // TODO: Clean up related data (bids, hands, snapshots) before deleting game
                // This will be implemented when we add those services

                await _repository.DeleteAsync(gameId, ct);

                _logger.LogInformation("Successfully deleted game {GameId}", gameId);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to delete game {GameId}", gameId);
                throw;
            }
        }

        private static long GenerateGameSeed()
        {
            var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);
            ulong u = BitConverter.ToUInt64(bytes, 0);
            return (long)(u & 0x7FFFFFFFFFFFFFFF);
        }
    }
}
