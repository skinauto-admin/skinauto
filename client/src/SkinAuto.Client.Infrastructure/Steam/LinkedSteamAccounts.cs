using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Infrastructure.Steam.Auth;

namespace SkinAuto.Client.Infrastructure.Steam;

// Which profile on this account already holds a given Steam account. Two profiles on one Steam account would bid
// against each other over one inventory, double-list the same item and fight over presence, each keeping its own
// ledger and neither aware of the other - so sign-in is refused, and this is what it asks.
internal sealed class LinkedSteamAccounts(IServiceScopeFactory scopes)
{
    public async Task<string?> ProfileHoldingAsync(ulong steamId, Guid excluding, CancellationToken cancellationToken = default)
    {
        using var scope = scopes.CreateScope();
        var others = await scope.ServiceProvider.GetRequiredService<ClientDbContext>()
            .Profiles.Where(p => p.Id != excluding).Select(p => new { p.Id, p.Name }).ToListAsync(cancellationToken);

        foreach (var profile in others)
        {
            if (await HeldSteamIdAsync(profile.Id, cancellationToken) == steamId)
            {
                return profile.Name;
            }
        }

        return null;
    }

    private async Task<ulong?> HeldSteamIdAsync(Guid profileId, CancellationToken cancellationToken)
    {
        using var scope = new ProfileScopeFactory(scopes, profileId).CreateScope();
        if (await scope.ServiceProvider.GetRequiredService<ClientDbContext>()
                .SteamAuthenticators.FirstOrDefaultAsync(cancellationToken) is { Linked: true } row)
        {
            return row.SteamId;
        }

        // Signed in but no authenticator yet: nothing names the account but the refresh token it signed in with. An
        // authenticator also outlives its session, which is why the row is asked first rather than only this.
        return await scope.ServiceProvider.GetRequiredService<ISecretStore>()
            .GetAsync(SecretNames.SteamMobileRefreshToken, cancellationToken) is { } refreshToken
            ? SteamAuthClient.SteamIdFromJwt(refreshToken)
            : null;
    }
}