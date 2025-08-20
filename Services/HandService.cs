// File: SeepGame/Services/HandService.cs
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;

namespace SeepGame.Services
{
    public class HandService : IHandService
    {
        private readonly IGameRepository _games;
        private readonly IHandSnapshotStore _handsStore;
        private readonly IBidSnapshotStore _bidStore;

        private static readonly ConcurrentDictionary<Guid, object> _locks = new();

        public HandService(IGameRepository games, IHandSnapshotStore handsStore, IBidSnapshotStore bidStore)
        {
            _games = games;
            _handsStore = handsStore;
            _bidStore = bidStore;
        }

        public async Task<HandSnapshot?> StartAfterBidAsync(Guid gameId, CancellationToken ct)
        {
            var game = await _games.GetAsync(gameId, ct);
            if (game is null) return null;

            var bid = await _bidStore.GetLatestAsync(gameId, ct);
            var placed = await _bidStore.GetPlacedBidAsync(gameId, ct);
            if (bid is null || placed is null) return null;

            var deckRaw = FullDeck().ToList();
            Shuffle(deckRaw, bid.ShuffleSeed);

            int idx = 0;
            CardDto Draw()
            {
                if (idx >= deckRaw.Count) throw new InvalidOperationException("Deck exhausted unexpectedly.");
                var t = deckRaw[idx++];
                return new CardDto { Suit = t.Suit, Rank = t.Rank, Value = t.Value };
            }

            var s0 = new List<CardDto>(4);
            var s1 = new List<CardDto>(4);
            var s2 = new List<CardDto>(4);
            var s3 = new List<CardDto>(4);
            for (int i = 0; i < 4; i++) s0.Add(Draw());
            for (int i = 0; i < 4; i++) s1.Add(Draw());
            for (int i = 0; i < 4; i++) s2.Add(Draw());
            for (int i = 0; i < 4; i++) s3.Add(Draw());
            var floor4 = new List<CardDto>(4);
            for (int i = 0; i < 4; i++) floor4.Add(Draw());

            var partial = new HandSnapshot
            {
                GameId = game.Id,
                HandNumber = bid.HandNumber,
                DealerSeat = bid.DealerSeat,
                TurnSeat = 0,
                Hands = new[] { s0.ToArray(), s1.ToArray(), s2.ToArray(), s3.ToArray() },
                FloorLoose = floor4.ToArray(),
                Houses = Array.Empty<HouseDto>(),
                CreatedAt = DateTime.UtcNow,

                HandPhase = HandPhase.Partial,
                DealingCompleted = false,
                ChaalCount = new[] { 0, 0, 0, 0 },
                IsBot = new[] { false, true, true, true },
                ChaalPhaseComplete = false
            };

            await _handsStore.StoreAsync(partial, ct);
            return partial;
        }

        public async Task<HandSnapshot?> CompleteAfterChaalAsync(Guid gameId, CancellationToken ct)
        {
            var game = await _games.GetAsync(gameId, ct);
            if (game is null) return null;

            var bid = await _bidStore.GetLatestAsync(gameId, ct);
            if (bid is null) return null;

            var current = await _handsStore.GetLatestAsync(gameId, ct);
            if (current is null) return null;

            if (current.HandPhase != HandPhase.Partial) return current;
            if (current.DealingCompleted) return current;
            if (current.ChaalCount is null || current.ChaalCount.Length < 4 || !current.ChaalCount.All(c => c == 1))
                return current;

            var sync = _locks.GetOrAdd(gameId, _ => new object());
            lock (sync)
            {
                var snapshot = _handsStore.GetLatestAsync(gameId, ct).GetAwaiter().GetResult();
                if (snapshot is null) return null;
                if (snapshot.HandPhase != HandPhase.Partial) return snapshot;
                if (snapshot.DealingCompleted) return snapshot;
                if (snapshot.ChaalCount is null || snapshot.ChaalCount.Length < 4 || !snapshot.ChaalCount.All(c => c == 1))
                    return snapshot;

                var deckRaw = FullDeck().ToList();
                Shuffle(deckRaw, bid.ShuffleSeed);

                int idx = 0;
                CardDto Draw()
                {
                    if (idx >= deckRaw.Count) throw new InvalidOperationException("Deck exhausted unexpectedly.");
                    var t = deckRaw[idx++];
                    return new CardDto { Suit = t.Suit, Rank = t.Rank, Value = t.Value };
                }

                // Consume the initial 20 (4×4 + 4 floor)
                for (int i = 0; i < 20; i++) Draw();

                var hands = new List<CardDto>[4]
                {
                    snapshot.Hands[0].ToList(),
                    snapshot.Hands[1].ToList(),
                    snapshot.Hands[2].ToList(),
                    snapshot.Hands[3].ToList()
                };

                const int target = 11; // top-up to 11 after chaal phase
                int remainingInDeck = deckRaw.Count - idx; // should be 32
                int neededTotal = (target - 4) * 4; // 7 per seat = 28

                if (neededTotal > remainingInDeck)
                    return snapshot; // idempotent

                while (hands.Any(h => h.Count < target))
                {
                    for (int seat = 0; seat < 4; seat++)
                    {
                        if (hands[seat].Count >= target) continue;
                        hands[seat].Add(Draw());
                    }
                }

                snapshot.Hands = hands.Select(h => h.ToArray()).ToArray();
                snapshot.HandPhase = HandPhase.Full;
                snapshot.DealingCompleted = true;

                _handsStore.StoreAsync(snapshot, ct).GetAwaiter().GetResult();
                return snapshot;
            }
        }

        public Task<HandSnapshot?> GetLatestAsync(Guid gameId, CancellationToken ct)
            => _handsStore.GetLatestAsync(gameId, ct);

        public Task StoreAsync(HandSnapshot snapshot, CancellationToken ct)
            => _handsStore.StoreAsync(snapshot, ct);

        public async Task<PlayActionResult?> PlayAsync(Guid gameId, PlayActionRequest request, CancellationToken ct)
        {
            var snapshot = await _handsStore.GetLatestAsync(gameId, ct);
            if (snapshot is null) return null;

            if (request.Seat < 0 || request.Seat > 3)
                throw new ArgumentOutOfRangeException(nameof(request.Seat), "Seat must be 0..3.");
            if (snapshot.TurnSeat != request.Seat)
                throw new InvalidOperationException("Not your turn.");

            var bidSnap = await _bidStore.GetLatestAsync(gameId, ct);
            var placed = await _bidStore.GetPlacedBidAsync(gameId, ct);
            if (bidSnap is null || placed is null)
                throw new InvalidOperationException("Bid state not found.");

            int bidderSeat = bidSnap.BidderSeat;
            int bidValue = placed.Value;

            var hand = snapshot.Hands[request.Seat]?.ToList() ?? new List<CardDto>();
            int idxHand = hand.FindIndex(c => SameCard(c, request.Card));
            if (idxHand < 0)
                throw new InvalidOperationException("You do not hold that card.");

            var table = snapshot.FloorLoose?.ToList() ?? new List<CardDto>();
            string type = request.Type?.Trim() ?? "";

            if (type.Equals("House", StringComparison.OrdinalIgnoreCase))
            {
                // Restrict house to bidder's chaal
                if (snapshot.HandPhase != HandPhase.Partial || request.Seat != bidderSeat || (snapshot.ChaalCount?[request.Seat] ?? 0) != 0)
                    throw new InvalidOperationException("House only allowed for bidder on their chaal.");

                var pick = (request.TablePick ?? Array.Empty<CardDto>()).ToList();
                if (pick.Count == 0)
                    throw new InvalidOperationException("Select table cards to form a house.");

                foreach (var pc in pick)
                {
                    int idxT = table.FindIndex(t => SameCard(t, pc));
                    if (idxT < 0) throw new InvalidOperationException("Selected table cards are no longer available.");
                }

                int sum = pick.Sum(c => c.Value) + request.Card.Value;
                if (sum != bidValue)
                    throw new InvalidOperationException($"Invalid house: {request.Card.Value}+{pick.Sum(c => c.Value)} != {bidValue}.");

                var thrown = hand[idxHand];
                hand.RemoveAt(idxHand);
                foreach (var pc in pick)
                {
                    int idxT = table.FindIndex(t => SameCard(t, pc));
                    table.RemoveAt(idxT);
                }

                var house = new HouseDto
                {
                    Value = bidValue,
                    Cards = new[] { thrown }.Concat(pick).ToArray(),
                    Owners = new[] { request.Seat }
                };

                var houses = (snapshot.Houses ?? Array.Empty<HouseDto>()).ToList();
                houses.Add(house);

                snapshot.Hands[request.Seat] = hand.ToArray();
                snapshot.FloorLoose = table.ToArray();
                snapshot.Houses = houses.ToArray();
                snapshot.TurnSeat = (snapshot.TurnSeat + 1) % 4;

                // chaal increment
                if (snapshot.HandPhase == HandPhase.Partial)
                {
                    if (snapshot.ChaalCount == null || snapshot.ChaalCount.Length < 4) snapshot.ChaalCount = new[] { 0, 0, 0, 0 };
                    if (snapshot.ChaalCount[request.Seat] == 0) snapshot.ChaalCount[request.Seat] = 1;
                    if (snapshot.ChaalCount.All(c => c == 1)) snapshot.ChaalPhaseComplete = true;
                }

                await _handsStore.StoreAsync(snapshot, ct);
                return new PlayActionResult { Snapshot = snapshot, Message = $"House created (value {bidValue})." };
            }
            else if (type.Equals("Throw", StringComparison.OrdinalIgnoreCase))
            {
                var thrown = hand[idxHand];
                var sameRank = table.Where(t => string.Equals(t.Rank, thrown.Rank, StringComparison.OrdinalIgnoreCase)).ToList();

                if (sameRank.Count > 0)
                {
                    hand.RemoveAt(idxHand);
                    foreach (var pc in sameRank)
                    {
                        int idxT = table.FindIndex(t => SameCard(t, pc));
                        if (idxT >= 0) table.RemoveAt(idxT);
                    }
                }
                else
                {
                    hand.RemoveAt(idxHand);
                    table.Add(thrown);
                }

                snapshot.Hands[request.Seat] = hand.ToArray();
                snapshot.FloorLoose = table.ToArray();
                snapshot.TurnSeat = (snapshot.TurnSeat + 1) % 4;

                // chaal increment
                if (snapshot.HandPhase == HandPhase.Partial)
                {
                    if (snapshot.ChaalCount == null || snapshot.ChaalCount.Length < 4) snapshot.ChaalCount = new[] { 0, 0, 0, 0 };
                    if (snapshot.ChaalCount[request.Seat] == 0) snapshot.ChaalCount[request.Seat] = 1;
                    if (snapshot.ChaalCount.All(c => c == 1)) snapshot.ChaalPhaseComplete = true;
                }

                await _handsStore.StoreAsync(snapshot, ct);
                return new PlayActionResult { Snapshot = snapshot, Message = sameRank.Count > 0 ? $"Auto-eat: captured rank {thrown.Rank}." : "Card thrown to table." };
            }
            else if (type.Equals("Capture", StringComparison.OrdinalIgnoreCase))
            {
                var pick = (request.TablePick ?? Array.Empty<CardDto>()).ToList();
                if (pick.Count == 0)
                    throw new InvalidOperationException("Select table cards to capture.");

                foreach (var pc in pick)
                {
                    int idxT = table.FindIndex(t => SameCard(t, pc));
                    if (idxT < 0) throw new InvalidOperationException("Selected table cards are no longer available.");
                }

                int sumPick = pick.Sum(c => c.Value);
                if (sumPick != request.Card.Value)
                    throw new InvalidOperationException($"Capture sum {sumPick} does not equal played card value {request.Card.Value}.");

                var thrown = hand[idxHand];
                hand.RemoveAt(idxHand);
                foreach (var pc in pick)
                {
                    int idxT = table.FindIndex(t => SameCard(t, pc));
                    table.RemoveAt(idxT);
                }

                snapshot.Hands[request.Seat] = hand.ToArray();
                snapshot.FloorLoose = table.ToArray();
                snapshot.TurnSeat = (snapshot.TurnSeat + 1) % 4;

                // chaal increment
                if (snapshot.HandPhase == HandPhase.Partial)
                {
                    if (snapshot.ChaalCount == null || snapshot.ChaalCount.Length < 4) snapshot.ChaalCount = new[] { 0, 0, 0, 0 };
                    if (snapshot.ChaalCount[request.Seat] == 0) snapshot.ChaalCount[request.Seat] = 1;
                    if (snapshot.ChaalCount.All(c => c == 1)) snapshot.ChaalPhaseComplete = true;
                }

                await _handsStore.StoreAsync(snapshot, ct);
                return new PlayActionResult { Snapshot = snapshot, Message = "Capture successful." };
            }
            else
            {
                throw new InvalidOperationException("Unknown action type. Use 'House', 'Throw', or 'Capture'.");
            }
        }

        private static IEnumerable<(string Suit, string Rank, int Value)> FullDeck()
        {
            string[] suits = { "Spades", "Hearts", "Diamonds", "Clubs" };
            (string Rank, int Value)[] ranks =
            {
                ("Ace",1), ("Two",2), ("Three",3), ("Four",4), ("Five",5),
                ("Six",6), ("Seven",7), ("Eight",8), ("Nine",9), ("Ten",10),
                ("Jack",11), ("Queen",12), ("King",13)
            };
            foreach (var s in suits)
                foreach (var r in ranks)
                    yield return (s, r.Rank, r.Value);
        }

        private static void Shuffle<T>(IList<T> list, long seed)
        {
            var rng = new Random(unchecked((int)seed));
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private static bool SameCard(CardDto a, CardDto b)
            => a.Value == b.Value
               && string.Equals(a.Rank, b.Rank, StringComparison.OrdinalIgnoreCase)
               && string.Equals(a.Suit, b.Suit, StringComparison.OrdinalIgnoreCase);
    }
}
