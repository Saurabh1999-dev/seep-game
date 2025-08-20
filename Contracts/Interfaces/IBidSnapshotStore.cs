using SeepGame.Contracts.Responses;

namespace SeepGame.Contracts.Interfaces
{
    public interface IBidSnapshotStore
    {
        Task StoreAsync(BidStartSnapshot snapshot, CancellationToken ct);
        Task<BidStartSnapshot?> GetLatestAsync(Guid gameId, CancellationToken ct);
        Task StorePlacedBidAsync(Guid gameId, PlaceBidResult result, CancellationToken ct);
        Task<PlaceBidResult?> GetPlacedBidAsync(Guid gameId, CancellationToken ct);
    }
}
