using SeepGame.Contracts.Responses;

namespace SeepGame.Contracts.Requests
{
    public class PlayActionRequest
    {
        public string Type { get; set; } = "";
        public int Seat { get; set; }
        public CardDto Card { get; set; } = new CardDto();
        public CardDto[]? TablePick { get; set; }
    }
}
