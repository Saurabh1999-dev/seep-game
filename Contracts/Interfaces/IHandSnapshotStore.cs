using SeepGame.Contracts.Responses;

namespace SeepGame.Contracts.Interfaces
{
    public interface IHandSnapshotStore
    {
        Task StoreAsync(HandSnapshot snapshot, CancellationToken ct);
        Task<HandSnapshot?> GetLatestAsync(Guid gameId, CancellationToken ct);
    }
}
