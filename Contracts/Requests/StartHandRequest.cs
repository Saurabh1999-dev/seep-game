namespace SeepGame.Contracts.Requests
{
    public class StartHandRequest
    {
        // Optional: override dealer seat (0..3) if needed in the future
        public int? DealerSeat { get; set; }
    }

}
