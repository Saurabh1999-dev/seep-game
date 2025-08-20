// File: SeepGame/Contracts/Responses/HandSnapshot.cs
using System;

namespace SeepGame.Contracts.Responses
{
    public class HandSnapshot
    {
        public Guid GameId { get; set; }
        public int HandNumber { get; set; }
        public int DealerSeat { get; set; }
        public int TurnSeat { get; set; }
        public CardDto[][] Hands { get; set; } = Array.Empty<CardDto[]>();
        public CardDto[] FloorLoose { get; set; } = Array.Empty<CardDto>();
        public HouseDto[] Houses { get; set; } = Array.Empty<HouseDto>();
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Phase/flags
        public HandPhase HandPhase { get; set; } = HandPhase.Partial;
        public bool DealingCompleted { get; set; } = false;

        // NEW: chaal phase tracking (each seat must play exactly one chaal)
        public int[] ChaalCount { get; set; } = new int[] { 0, 0, 0, 0 };

        // NEW: seat bot flags (true if that seat is controlled by bot)
        public bool[] IsBot { get; set; } = new bool[] { false, false, false, false };

        // Optional helper
        public bool ChaalPhaseComplete { get; set; } = false;
    }

    public enum HandPhase { Bid = 0, Partial = 1, Full = 2 }
}
