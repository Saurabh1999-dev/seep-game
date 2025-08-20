// File: SeepGame/Services/BotService.cs
using System;
using System.Linq;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;

namespace SeepGame.Services
{
    public interface IBotService
    {
        PlayActionRequest? ChooseMove(HandSnapshot snap, int bidderSeat, int bidValue);
    }

    public class BotService : IBotService
    {
        public PlayActionRequest? ChooseMove(HandSnapshot snap, int bidderSeat, int bidValue)
        {
            int seat = snap.TurnSeat;
            var hand = (snap.Hands[seat] ?? Array.Empty<CardDto>()).ToList();
            var floor = (snap.FloorLoose ?? Array.Empty<CardDto>()).ToList();

            if (hand.Count == 0) return null;

            bool SameRank(CardDto a, CardDto b)
                => string.Equals(a.Rank, b.Rank, StringComparison.OrdinalIgnoreCase) || a.Value == b.Value;

            bool inPartial = snap.HandPhase == HandPhase.Partial;
            bool isBidder = seat == bidderSeat;
            bool bidderChaalNotDone = (snap.ChaalCount != null && snap.ChaalCount.Length == 4 && snap.ChaalCount[seat] == 0);

            // Partial: try House only for bidder's chaal
            if (inPartial && isBidder && bidderChaalNotDone)
            {
                foreach (var h in hand.OrderByDescending(c => c.Value))
                {
                    var f = floor.FirstOrDefault(x => x.Value + h.Value == bidValue);
                    if (f != null)
                    {
                        return new PlayActionRequest
                        {
                            Type = "House",
                            Seat = seat,
                            Card = h,
                            TablePick = new[] { f }
                        };
                    }
                }
            }

            // Try same-rank/ same-value capture
            foreach (var h in hand.OrderByDescending(c => c.Value))
            {
                var f = floor.FirstOrDefault(x => SameRank(x, h));
                if (f != null)
                {
                    return new PlayActionRequest
                    {
                        Type = "Capture",
                        Seat = seat,
                        Card = h,
                        TablePick = new[] { f }
                    };
                }
            }

            // Otherwise throw lowest
            var lowest = hand.OrderBy(c => c.Value).First();
            return new PlayActionRequest
            {
                Type = "Throw",
                Seat = seat,
                Card = lowest
            };
        }
    }
}
