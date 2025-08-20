using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;
using System.Collections.Concurrent;

namespace SeepGame.Services
{
    public class InMemoryBidSnapshotStore : IBidSnapshotStore
    {
        private static readonly ConcurrentDictionary<Guid, BidStartSnapshot> _byGame = new();
        private static readonly ConcurrentDictionary<Guid, PlaceBidResult> _placed = new();

        public Task StoreAsync(BidStartSnapshot snapshot, CancellationToken ct)
        {
            _byGame[snapshot.GameId] = snapshot;
            return Task.CompletedTask;
        }

        public Task<BidStartSnapshot?> GetLatestAsync(Guid gameId, CancellationToken ct)
        {
            _byGame.TryGetValue(gameId, out var snap);
            return Task.FromResult(snap);
        }

        public Task StorePlacedBidAsync(Guid gameId, PlaceBidResult result, CancellationToken ct)
        {
            _placed[gameId] = result;
            return Task.CompletedTask;
        }

        public Task<PlaceBidResult?> GetPlacedBidAsync(Guid gameId, CancellationToken ct)
        {
            _placed.TryGetValue(gameId, out var res);
            return Task.FromResult(res);
        }
    }
}
