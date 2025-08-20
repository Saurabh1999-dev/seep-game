using SeepGame.Entities;

namespace SeepGame.Contracts.Interfaces
{
    public interface IGameRepository
    {
        Task<GameRecord?> GetAsync(Guid id, CancellationToken ct);
        Task<(IReadOnlyList<GameRecord> Items, int Total)> ListAsync(int skip, int take, CancellationToken ct);
        Task<GameRecord> CreateAsync(int rulesVersion, long seed, CancellationToken ct);
        Task DeleteAsync(Guid id, CancellationToken ct);
    }
}
