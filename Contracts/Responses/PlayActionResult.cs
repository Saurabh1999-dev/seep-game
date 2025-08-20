namespace SeepGame.Contracts.Responses
{
    public class PlayActionResult
    {
        public HandSnapshot Snapshot { get; set; } = new HandSnapshot();
        public string Message { get; set; } = "OK";
    }
}
