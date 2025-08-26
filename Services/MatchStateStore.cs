using System.Collections.Concurrent;

namespace SeepGame.Services
{
    public interface IMatchStateStore
    {
        Task<MatchState?> GetAsync(Guid gameId, CancellationToken ct);
        Task StoreAsync(MatchState state, CancellationToken ct);
    }

    public class InMemoryMatchStateStore : IMatchStateStore
    {
        private static readonly ConcurrentDictionary<Guid, MatchState> _matchStates = new();

        public Task<MatchState?> GetAsync(Guid gameId, CancellationToken ct)
        {
            _matchStates.TryGetValue(gameId, out var state);
            return Task.FromResult(state);
        }

        public Task StoreAsync(MatchState state, CancellationToken ct)
        {
            _matchStates[state.GameId] = state;
            return Task.CompletedTask;
        }
    }

    public class MatchState
    {
        public Guid GameId { get; set; }
        public int CurrentHandNumber { get; set; } = 1;
        public int DealerSeat { get; set; } = 0;
        public int? LastCaptureSeat { get; set; }

        // Partnership cumulative scores across hands
        public int Team1Total { get; set; } // Seats 0+2
        public int Team2Total { get; set; } // Seats 1+3

        // Game completion tracking
        public bool IsGameComplete { get; set; }
        public int WinningTeam { get; set; } // 0 = none, 1 = team1, 2 = team2
        public DateTime? CompletedAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}