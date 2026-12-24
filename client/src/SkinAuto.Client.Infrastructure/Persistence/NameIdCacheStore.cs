using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Infrastructure.Persistence;

internal sealed class NameIdCacheStore(ClientDbContext db) : INameIdCacheStore
{
    public async Task<bool> IsEmptyAsync(Game game, CancellationToken cancellationToken = default) =>
        !await db.NameIdCache.AnyAsync(n => n.Game == game, cancellationToken);

    public async Task ReplaceAllAsync(Game game, IReadOnlyList<NameIdEntry> entries, CancellationToken cancellationToken = default)
    {
        await db.NameIdCache.Where(n => n.Game == game).ExecuteDeleteAsync(cancellationToken);
        db.NameIdCache.AddRange(entries.Select(e => new NameIdCache { Game = game, NameId = e.NameId, MarketHashName = e.MarketHashName }));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<long, string>> SnapshotAsync(Game game, CancellationToken cancellationToken = default) =>
        await db.NameIdCache.AsNoTracking().Where(n => n.Game == game).ToDictionaryAsync(n => n.NameId, n => n.MarketHashName, cancellationToken);

    public async Task<Game?> ResolveGameAsync(string marketHashName, CancellationToken cancellationToken = default) =>
        await db.NameIdCache.AsNoTracking()
            .Where(n => n.MarketHashName == marketHashName)
            .Select(n => (Game?)n.Game)
            .FirstOrDefaultAsync(cancellationToken);
}