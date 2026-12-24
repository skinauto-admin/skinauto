using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Infrastructure.Operators.Steam;

namespace SkinAuto.Client.Infrastructure.Persistence;

internal sealed class SteamItemFactsStore(ClientDbContext db) : ISteamItemFactsStore
{
    public async Task<SteamItemFacts?> FindAsync(int appId, string marketHashName, CancellationToken cancellationToken = default) =>
        await db.SteamItemFacts.AsNoTracking()
            .FirstOrDefaultAsync(f => f.AppId == appId && f.MarketHashName == marketHashName, cancellationToken);

    // Upsert rather than insert: the facts are immutable, so a second writer racing the first is writing the same row.
    public async Task SaveAsync(SteamItemFacts facts, CancellationToken cancellationToken = default)
    {
        var existing = await db.SteamItemFacts
            .FirstOrDefaultAsync(f => f.AppId == facts.AppId && f.MarketHashName == facts.MarketHashName, cancellationToken);
        if (existing is null)
        {
            db.SteamItemFacts.Add(facts);
        }
        else
        {
            existing.BucketGroupId = facts.BucketGroupId;
            existing.Filters = facts.Filters;
            existing.Commodity = facts.Commodity;
            existing.IconUrl = facts.IconUrl ?? existing.IconUrl;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}