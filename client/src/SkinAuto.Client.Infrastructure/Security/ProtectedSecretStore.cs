using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Persistence;
using System.Security.Cryptography;

namespace SkinAuto.Client.Infrastructure.Security;

internal sealed class ProtectedSecretStore(ClientDbContext db, IDataProtectionProvider provider, ILogger<ProtectedSecretStore> logger) : ISecretStore
{
    private const string Purpose = "SkinAuto.Client.Secrets.v1";
    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    public async Task<string?> GetAsync(string name, CancellationToken cancellationToken = default)
    {
        var ciphertext = (await ProfileAsync(name, cancellationToken))?.Ciphertext;
        if (ciphertext == null)
        {
            return null;
        }

        // The keys that sealed it live on the machine that wrote it, so a data folder copied from another PC (or a wiped key
        // ring) cannot be read here. Treated as never set: the user enters the key again, and SetAsync overwrites it.
        try
        {
            return _protector.Unprotect(ciphertext);
        }
        catch (CryptographicException e)
        {
            logger.Undecryptable(name, e);
            return null;
        }
    }

    public async Task SetAsync(string name, string value, CancellationToken cancellationToken = default)
    {
        var ciphertext = _protector.Protect(value);
        if (await ProfileAsync(name, cancellationToken) is { } existing)
        {
            existing.Ciphertext = ciphertext;
        }
        else
        {
            db.ProtectedSecrets.Add(new ProtectedSecret { Name = name, Ciphertext = ciphertext });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(string name, CancellationToken cancellationToken = default)
    {
        if (await ProfileAsync(name, cancellationToken) is { } secret)
        {
            db.ProtectedSecrets.Remove(secret);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public Task<bool> ContainsAsync(string name, CancellationToken cancellationToken = default) =>
        db.ProtectedSecrets.AnyAsync(s => s.Name == name, cancellationToken);

    // FirstOrDefault (not FindAsync) so the query filter applies - FindAsync bypasses it.
    private Task<ProtectedSecret?> ProfileAsync(string name, CancellationToken cancellationToken) =>
        db.ProtectedSecrets.FirstOrDefaultAsync(s => s.Name == name, cancellationToken);
}