using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Accounts;

namespace SkinAuto.Client.Infrastructure.Persistence;

internal sealed class ProfileStore(ClientDbContext db) : IProfileStore
{
    public async Task<IReadOnlyList<Profile>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.Profiles.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).ToListAsync(cancellationToken);

    public async Task<Profile?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.Profiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Profile>> ListPendingDeletionAsync(CancellationToken cancellationToken = default) =>
        await db.Profiles.IgnoreQueryFilters().Where(p => p.DeletionRequestedAt != null).ToListAsync(cancellationToken);

    // Case-insensitive, because "Main" and "main" are the same name to whoever is reading the selector - and collated
    // rather than LIKE, which would read a '%' or '_' in a profile name as a wildcard and refuse an unrelated one.
    public async Task<bool> NameTakenAsync(string name, Guid? excluding, CancellationToken cancellationToken = default)
    {
        var trimmed = name.Trim();
        return await db.Profiles.AnyAsync(
            p => p.Id != excluding && EF.Functions.Collate(p.Name, "NOCASE") == trimmed, cancellationToken);
    }

    public async Task<Profile> CreateAsync(string name, CancellationToken cancellationToken = default)
    {
        var profile = Profile.Create(name, DateTimeOffset.UtcNow);
        db.Profiles.Add(profile);
        await db.SaveChangesAsync(cancellationToken);
        return profile;
    }

    public async Task UpdateAsync(Profile profile, CancellationToken cancellationToken = default)
    {
        db.Profiles.Update(profile);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Profile profile, CancellationToken cancellationToken = default)
    {
        db.Profiles.Remove(profile);
        await db.SaveChangesAsync(cancellationToken);
    }
}