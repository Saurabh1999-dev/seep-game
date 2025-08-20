using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;

namespace SeepGame.Contracts.Interfaces
{
    public interface IGameService
    {
        Task<GameResponse> CreateAsync(CreateGameRequest request, CancellationToken ct);
        Task<GameResponse?> GetAsync(Guid gameId, CancellationToken ct);
        Task<(IReadOnlyList<GameResponse> Items, int Total)> ListAsync(int skip, int take, CancellationToken ct);
        Task<bool> DeleteAsync(Guid gameId, CancellationToken ct);
    }
}
