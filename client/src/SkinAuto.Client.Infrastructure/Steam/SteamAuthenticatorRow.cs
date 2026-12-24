using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Domain.Custody;
using SkinAuto.Client.Infrastructure.Persistence;

namespace SkinAuto.Client.Infrastructure.Steam;

internal static class SteamAuthenticatorRow
{
    public static async Task UpsertAsync(ClientDbContext db, ulong steamId, bool backupsAcknowledged, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var row = await db.SteamAuthenticators.FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            db.SteamAuthenticators.Add(SteamAuthenticator.Link(steamId, backupsAcknowledged, now));
        }
        else
        {
            row.RelinkTo(steamId, backupsAcknowledged, now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}