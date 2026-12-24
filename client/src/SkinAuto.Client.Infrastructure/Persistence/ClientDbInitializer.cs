using Microsoft.EntityFrameworkCore;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class ClientDbInitializer(ClientDbContext db)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await db.Database.MigrateAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
    }
}