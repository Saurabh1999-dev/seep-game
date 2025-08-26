using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;

namespace SeepGame.Contracts.Interfaces
{
    public interface IHandService
    {
        Task<HandSnapshot?> StartAfterBidAsync(Guid gameId, CancellationToken ct);        // build partial 4+4+4+4+floor
        //Task<HandSnapshot?> CompleteAfterPartialAsync(Guid gameId, CancellationToken ct); // finish to 12
        Task<HandSnapshot?> GetLatestAsync(Guid gameId, CancellationToken ct);
        Task<PlayActionResult?> PlayAsync(Guid gameId, PlayActionRequest request, CancellationToken ct);
        Task StoreAsync(HandSnapshot snapshot, CancellationToken ct);
        Task<HandSnapshot?> CompleteAfterChaalAsync(Guid gameId, CancellationToken ct);
    }
}
