using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;
using SeepGame.Entities;
using System.Security.Cryptography;

namespace SeepGame.Services
{
    public class GameService : IGameService
    {
        private readonly IGameRepository _repo;

        public GameService(IGameRepository repo) => _repo = repo;

        public async Task<GameResponse> CreateAsync(CreateGameRequest request, CancellationToken ct)
        {
            var rulesVersion = request.RulesVersion.GetValueOrDefault(1);

            // Generate a 64-bit seed securely
            long seed = BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long)), 0);

            GameRecord rec = await _repo.CreateAsync(rulesVersion, seed, ct);

            return new GameResponse
            {
                GameId = rec.Id,
                RulesVersion = rec.RulesVersion,
                Seed = rec.Seed,
                CreatedAt = rec.CreatedAt
            };
        }

        public async Task<GameResponse?> GetAsync(Guid gameId, CancellationToken ct)
        {
            var rec = await _repo.GetAsync(gameId, ct);
            if (rec is null) return null;

            return new GameResponse
            {
                GameId = rec.Id,
                RulesVersion = rec.RulesVersion,
                Seed = rec.Seed,
                CreatedAt = rec.CreatedAt
            };
        }

        public async Task<(IReadOnlyList<GameResponse> Items, int Total)> ListAsync(int skip, int take, CancellationToken ct)
        {
            var (items, total) = await _repo.ListAsync(skip, take, ct);
            var mapped = items.Select(rec => new GameResponse
            {
                GameId = rec.Id,
                RulesVersion = rec.RulesVersion,
                Seed = rec.Seed,
                CreatedAt = rec.CreatedAt
            }).ToList();

            return (mapped, total);
        }

        public async Task<bool> DeleteAsync(Guid gameId, CancellationToken ct)
        {
            var found = await _repo.GetAsync(gameId, ct);
            if (found is null) return false;

            await _repo.DeleteAsync(gameId, ct);
            return true;
        }
    }
}
