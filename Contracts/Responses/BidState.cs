namespace SeepGame.Contracts.Responses
{
    public class BidState
    {
        public Guid GameId { get; set; }
        public int HandNumber { get; set; }
        public int DealerSeat { get; set; }
        public int BidderSeat { get; set; }
        public CardDto[] BidderCards { get; set; } = Array.Empty<CardDto>();
        public int MinBid { get; set; } = 9;
        public int MaxBid { get; set; } = 13;
        public int[] FloorFaceDown { get; set; } = Array.Empty<int>();
    }
}
