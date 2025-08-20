using System.Security.Cryptography;
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;

namespace SeepGame.Services
{
    public class BidService : IBidService
    {
        private readonly IGameRepository _games;
        private readonly IBidSnapshotStore _store;
        private readonly IHandSnapshotStore _handsStore;

        public BidService(IGameRepository games, IBidSnapshotStore store, IHandSnapshotStore handsStore)
        {
            _games = games;
            _store = store;
            _handsStore = handsStore;
        }

        public async Task<BidStartSnapshot?> StartBidAsync(Guid gameId, StartBidRequest request, CancellationToken ct)
        {
            var game = await _games.GetAsync(gameId, ct);
            if (game is null) return null;

            int handNumber = 1;
            int dealerSeat = request.DealerSeat.HasValue ? Math.Clamp(request.DealerSeat.Value, 0, 3) : 0; // keep simple
            int bidderSeat = 0; // Forehand Seat0 in this flow

            long salt = NewSalt();
            int attempts = 0;
            long chosenSeed = 0;

            CardDto[][] seatHands4 = new CardDto[4][] { Array.Empty<CardDto>(), Array.Empty<CardDto>(), Array.Empty<CardDto>(), Array.Empty<CardDto>() };
            CardDto[] floor4 = Array.Empty<CardDto>();

            while (true)
            {
                attempts++;

                var deckRaw = FullDeck().ToList();
                long attemptSeed = MixSeedWithSalt(game.Seed, handNumber, dealerSeat, attempts, salt);
                Shuffle(deckRaw, attemptSeed);

                int idx = 0;
                CardDto Draw()
                {
                    if (idx >= deckRaw.Count) throw new InvalidOperationException("Deck exhausted unexpectedly.");
                    var t = deckRaw[idx++];
                    return ToCardDto(t);
                }

                var s0 = new List<CardDto>(4);
                var s1 = new List<CardDto>(4);
                var s2 = new List<CardDto>(4);
                var s3 = new List<CardDto>(4);
                for (int i = 0; i < 4; i++) s0.Add(Draw());
                for (int i = 0; i < 4; i++) s1.Add(Draw());
                for (int i = 0; i < 4; i++) s2.Add(Draw());
                for (int i = 0; i < 4; i++) s3.Add(Draw());
                seatHands4 = new[] { s0.ToArray(), s1.ToArray(), s2.ToArray(), s3.ToArray() };

                var f4 = new List<CardDto>(4);
                for (int i = 0; i < 4; i++) f4.Add(Draw());
                floor4 = f4.ToArray();

                bool forehandHasQualifying = seatHands4[0].Any(c => c.Value >= 9);
                if (forehandHasQualifying)
                {
                    chosenSeed = attemptSeed;
                    break;
                }

                if (attempts > 50)
                {
                    chosenSeed = attemptSeed;
                    break;
                }
            }

            var snapshot = new BidStartSnapshot
            {
                GameId = game.Id,
                HandNumber = handNumber,
                DealerSeat = dealerSeat,
                BidderSeat = bidderSeat,
                BidderCards = seatHands4[0],
                FloorFaceDown = new[] { 0, 1, 2, 3 },
                ShuffleSeed = chosenSeed,
                ShuffleAttempt = attempts,
                Salt = salt,
                CreatedAt = DateTime.UtcNow
            };

            await _store.StoreAsync(snapshot, ct);
            return snapshot;
        }

        public Task<BidStartSnapshot?> ReshuffleAsync(Guid gameId, CancellationToken ct)
            => StartBidAsync(gameId, new StartBidRequest(), ct);

        public async Task<PlaceBidResult?> PlaceBidAsync(Guid gameId, PlaceBidRequest request, CancellationToken ct)
        {
            var snap = await _store.GetLatestAsync(gameId, ct);
            if (snap is null) return null;

            int value = request.Value;
            if (value < 9 || value > 13)
                throw new ArgumentOutOfRangeException(nameof(request.Value), "Bid must be between 9 and 13.");

            // Rebuild partial deal: 4 to each seat, then 4 floor
            var deckRaw = FullDeck().ToList();
            Shuffle(deckRaw, snap.ShuffleSeed);

            int idx = 0;
            CardDto Draw()
            {
                if (idx >= deckRaw.Count) throw new InvalidOperationException("Deck exhausted unexpectedly.");
                var t = deckRaw[idx++];
                return ToCardDto(t);
            }

            var s0 = new List<CardDto>(4);
            var s1 = new List<CardDto>(4);
            var s2 = new List<CardDto>(4);
            var s3 = new List<CardDto>(4);
            for (int i = 0; i < 4; i++) s0.Add(Draw());
            for (int i = 0; i < 4; i++) s1.Add(Draw());
            for (int i = 0; i < 4; i++) s2.Add(Draw());
            for (int i = 0; i < 4; i++) s3.Add(Draw());

            var floorCards = new List<CardDto>(4);
            for (int i = 0; i < 4; i++) floorCards.Add(Draw());

            // Must hold exact V (Seat0)
            bool holdsExact = s0.Any(c => c.Value == value);
            if (!holdsExact)
                throw new InvalidOperationException($"You must hold a card equal to {value} to place this bid.");

            // Floor must be able to make V (single or subset)
            bool tableHasExact = floorCards.Any(c => c.Value == value);
            bool tableHasSubset = tableHasExact || AnySubsetSumsTo(floorCards.Select(c => c.Value).ToArray(), value);
            //if (!tableHasSubset)
            //    throw new InvalidOperationException($"Table cards cannot make {value}. Select another bid.");

            // Initialize partial snapshot (4 each + revealed floor, Seat0 turn)
            var partial = new HandSnapshot
            {
                GameId = snap.GameId,
                HandNumber = snap.HandNumber,
                DealerSeat = snap.DealerSeat,
                TurnSeat = 0,
                Hands = new[]
                {
                    s0.ToArray(),
                    s1.ToArray(),
                    s2.ToArray(),
                    s3.ToArray()
                },
                FloorLoose = floorCards.ToArray(),
                Houses = Array.Empty<HouseDto>(),
                CreatedAt = DateTime.UtcNow
            };

            await _handsStore.StoreAsync(partial, ct);

            var result = new PlaceBidResult
            {
                GameId = snap.GameId,
                HandNumber = snap.HandNumber,
                DealerSeat = snap.DealerSeat,
                BidderSeat = snap.BidderSeat,
                Value = value,
                PlacedAt = DateTime.UtcNow,
                TableCards = floorCards.ToArray()
            };

            await _store.StorePlacedBidAsync(gameId, result, ct);
            return result;
        }

        // Helpers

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

        private static long MixSeedWithSalt(long baseSeed, int handNumber, int dealerSeat, int attempt, long salt)
        {
            unchecked
            {
                const long C1 = (long)0x9E3779B97F4A7C15L;
                const long C2 = (long)0xBF58476D1CE4E5B9L;
                const long C3 = (long)0x94D049BB133111EBL;

                long x = baseSeed ^ salt;
                x ^= ((long)handNumber * C1);
                x ^= ((long)dealerSeat * C2);
                x ^= ((long)attempt * C3);
                x ^= (x << 13);
                x ^= (x >> 7);
                x ^= (x << 17);
                return x;
            }
        }

        private static long NewSalt()
        {
            Span<byte> b = stackalloc byte[8];
            RandomNumberGenerator.Fill(b);
            return BitConverter.ToInt64(b);
        }

        private static CardDto ToCardDto((string Suit, string Rank, int Value) c)
            => new() { Suit = c.Suit, Rank = c.Rank, Value = c.Value };

        private static bool AnySubsetSumsTo(int[] nums, int target)
        {
            int n = nums.Length;
            for (int mask = 1; mask < (1 << n); mask++)
            {
                int sum = 0;
                for (int i = 0; i < n; i++)
                    if ((mask & (1 << i)) != 0) sum += nums[i];
                if (sum == target) return true;
            }
            return false;
        }
    }
}
