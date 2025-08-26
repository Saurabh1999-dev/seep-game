

using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;

namespace SeepGame.Contracts.Interfaces
{
    public interface IBidService
    {
        Task<BidStartSnapshot?> StartBidAsync(Guid gameId, StartBidRequest request, CancellationToken ct);
        Task<BidStartSnapshot?> ReshuffleAsync(Guid gameId, CancellationToken ct);
        Task<PlaceBidResult?> PlaceBidAsync(Guid gameId, PlaceBidRequest request, CancellationToken ct);

    }
}
