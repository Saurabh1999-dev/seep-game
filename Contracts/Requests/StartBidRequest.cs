namespace SeepGame.Contracts.Requests
{
    public class StartBidRequest
    {
        public int? DealerSeat { get; set; } // optional fixed dealer; otherwise server randomizes
    }
}
