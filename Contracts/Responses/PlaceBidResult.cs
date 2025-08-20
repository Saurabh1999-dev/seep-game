namespace SeepGame.Contracts.Responses
{
    public class PlaceBidResult
    {
        public Guid GameId { get; set; }
        public int HandNumber { get; set; }
        public int DealerSeat { get; set; }
        public int BidderSeat { get; set; }
        public int Value { get; set; }
        public DateTime PlacedAt { get; set; } = DateTime.UtcNow;
        public CardDto[] TableCards { get; set; } = Array.Empty<CardDto>();
    }
}
