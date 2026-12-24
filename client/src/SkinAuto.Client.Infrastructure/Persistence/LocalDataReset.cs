using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Infrastructure.Accounts;

namespace SkinAuto.Client.Infrastructure.Persistence;

internal sealed class LocalDataReset(
    ClientDbContext db,
    ActiveProfileStore activeProfile,
    ProfileServices profiles,
    IEnumerable<IVenueAccountCache> venueCaches) : ILocalDataReset
{
    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        activeProfile.SetProfile(null);

        // Every profile's books, schedules and bot state go by being dropped rather than cleared one field at a time - a
        // reset that has to remember each piece of state is a reset that forgets the next one somebody adds.
        profiles.Clear();
        foreach (var venueCache in venueCaches)
        {
            venueCache.Clear();
        }

        // Deleting the profiles takes every row they own with them, by the cascade the schema declares.
        await db.Profiles.IgnoreQueryFilters().ExecuteDeleteAsync(cancellationToken);
        await db.NameIdCache.ExecuteDeleteAsync(cancellationToken);
        await db.Settings.ExecuteDeleteAsync(cancellationToken);
    }
}