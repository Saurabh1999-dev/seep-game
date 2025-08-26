using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Responses;
using System.Collections.Concurrent;

namespace SeepGame.Services
{
    public class InMemoryBidSnapshotStore : IBidSnapshotStore
    {
        private static readonly ConcurrentDictionary<Guid, BidStartSnapshot> _bidSnapshots = new();
        private static readonly ConcurrentDictionary<Guid, PlaceBidResult> _placedBids = new();

        public Task StoreAsync(BidStartSnapshot snapshot, CancellationToken ct)
        {
            _bidSnapshots[snapshot.GameId] = snapshot;
            return Task.CompletedTask;
        }

        public Task<BidStartSnapshot?> GetLatestAsync(Guid gameId, CancellationToken ct)
        {
            _bidSnapshots.TryGetValue(gameId, out var snapshot);
            return Task.FromResult(snapshot);
        }

        public Task StorePlacedBidAsync(Guid gameId, PlaceBidResult result, CancellationToken ct)
        {
            _placedBids[gameId] = result;
            return Task.CompletedTask;
        }

        public Task<PlaceBidResult?> GetPlacedBidAsync(Guid gameId, CancellationToken ct)
        {
            _placedBids.TryGetValue(gameId, out var result);
            return Task.FromResult(result);
        }
    }
}