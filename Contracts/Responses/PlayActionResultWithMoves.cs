using System.Collections.Generic;

namespace SeepGame.Contracts.Responses
{
    public class MoveTraceDto
    {
        public int Seat { get; set; }
        public string Type { get; set; } = "";
        public CardDto? HandCard { get; set; }
        public CardDto[] TablePick { get; set; } = System.Array.Empty<CardDto>();
        public int? HouseValue { get; set; }
    }

    public class PlayActionResultWithMoves
    {
        public HandSnapshot Snapshot { get; set; } = new HandSnapshot();
        public string Message { get; set; } = "";
        public List<MoveTraceDto> Moves { get; set; } = new List<MoveTraceDto>();
    }
}
