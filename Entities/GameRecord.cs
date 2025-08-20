using System.ComponentModel.DataAnnotations;

namespace SeepGame.Entities
{
    public class GameRecord
    {
        [Key] public Guid Id { get; set; }
        public int RulesVersion { get; set; }
        public long Seed { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
