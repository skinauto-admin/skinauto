using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class SettingsStore(ClientDbContext db) : ISettingsStore
{
    public async Task<Settings> GetAsync(CancellationToken cancellationToken = default)
    {
        var settings = await db.Settings.FirstOrDefaultAsync(s => s.Id == Settings.SingletonId, cancellationToken);
        if (settings == null)
        {
            settings = new Settings();
            db.Settings.Add(settings);
            await db.SaveChangesAsync(cancellationToken);
        }

        return settings;
    }

    public async Task SaveAsync(Settings settings, CancellationToken cancellationToken = default)
    {
        if (!db.Settings.Local.Contains(settings))
        {
            db.Settings.Update(settings);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}