using Microsoft.EntityFrameworkCore;
using SeepGame.Contracts.Interfaces;
using SeepGame.Data;
using SeepGame.Entities;

namespace SeepGame.Repositories
{
    public class GameRepository : IGameRepository
    {
        private readonly SeepDbContext _db;

        public GameRepository(SeepDbContext db) => _db = db;

        public async Task<GameRecord?> GetAsync(Guid id, CancellationToken ct)
        {
            return await _db.Games.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        }

        public async Task<(IReadOnlyList<GameRecord> Items, int Total)> ListAsync(int skip, int take, CancellationToken ct)
        {
            var query = _db.Games.AsNoTracking().OrderByDescending(x => x.CreatedAt);
            var total = await query.CountAsync(ct);
            var items = await query.Skip(skip).Take(take).ToListAsync(ct);
            return (items, total);
        }

        public async Task<GameRecord> CreateAsync(int rulesVersion, long seed, CancellationToken ct)
        {
            try
            {
                var rec = new GameRecord
                {
                    Id = Guid.NewGuid(),
                    RulesVersion = rulesVersion,
                    Seed = seed,
                    CreatedAt = DateTime.UtcNow
                };

                _db.Games.Add(rec);
                await _db.SaveChangesAsync(ct);

                return rec;
            }
            catch (Exception ex)
            {
                // Log and rethrow with more context
                throw new InvalidOperationException($"Failed to create game record: {ex.Message}", ex);
            }
        }

        // UPDATE your existing DeleteAsync method:
        public async Task DeleteAsync(Guid id, CancellationToken ct)
        {
            try
            {
                var rec = await _db.Games.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (rec != null)
                {
                    _db.Games.Remove(rec);
                    await _db.SaveChangesAsync(ct);
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Failed to delete game {id}: {ex.Message}", ex);
            }
        }
    }
}
