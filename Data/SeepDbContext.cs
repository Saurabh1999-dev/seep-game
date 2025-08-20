using Microsoft.EntityFrameworkCore;
using SeepGame.Entities;

namespace SeepGame.Data
{
    public class SeepDbContext : DbContext
    {
        public SeepDbContext(DbContextOptions<SeepDbContext> options) : base(options) { }

        public DbSet<GameRecord> Games => Set<GameRecord>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<GameRecord>()
                .HasIndex(g => g.CreatedAt);
        }
    }
}
