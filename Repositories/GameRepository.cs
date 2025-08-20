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
            var rec = new GameRecord
            {
                Id = Guid.NewGuid(),
                RulesVersion = rulesVersion,
                Seed = seed
            };
            _db.Games.Add(rec);
            await _db.SaveChangesAsync(ct);
            return rec;
        }

        public async Task DeleteAsync(Guid id, CancellationToken ct)
        {
            var rec = await _db.Games.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (rec is null) return;
            _db.Games.Remove(rec);
            await _db.SaveChangesAsync(ct);
        }
    }
}
