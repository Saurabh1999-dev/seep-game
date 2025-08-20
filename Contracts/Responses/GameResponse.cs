namespace SeepGame.Contracts.Responses
{
    public class GameResponse
    {
        public Guid GameId { get; set; }
        public int RulesVersion { get; set; }
        public long Seed { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
