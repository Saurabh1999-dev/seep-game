namespace SeepGame.Contracts.Responses
{
    public class BidStartSnapshot
    {
        public Guid GameId { get; set; }
        public int HandNumber { get; set; }
        public int DealerSeat { get; set; }
        public int BidderSeat { get; set; }

        // Seat0-only: 4-card preview
        public CardDto[] BidderCards { get; set; } = Array.Empty<CardDto>();

        public int[] FloorFaceDown { get; set; } = Array.Empty<int>();
        public long ShuffleSeed { get; set; }
        public int ShuffleAttempt { get; set; }
        public long Salt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
