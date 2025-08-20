using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Responses;
using System.Collections.Concurrent;

namespace SeepGame.Services
{
    public class InMemoryHandSnapshotStore : IHandSnapshotStore
    {
        private static readonly ConcurrentDictionary<Guid, HandSnapshot> _byGame = new();

        public Task StoreAsync(HandSnapshot snapshot, CancellationToken ct)
        {
            _byGame[snapshot.GameId] = snapshot;
            return Task.CompletedTask;
        }

        public Task<HandSnapshot?> GetLatestAsync(Guid gameId, CancellationToken ct)
        {
            _byGame.TryGetValue(gameId, out var snap);
            return Task.FromResult(snap);
        }
    }
}
