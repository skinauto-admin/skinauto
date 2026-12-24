using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Infrastructure.Operators.Steam;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Profiles;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Profiles;

// Phase 3a gave each profile its own books and bot state; this is custody. The Steam session, the token it mints and the
// wallet it reads were one per app, so a second profile signed in as a second Steam account would have been trading the
// first account's inventory with the first account's money.
public class ProfileCustodyTests : IntegrationTest
{
    private const ulong OtherSteamId = 76561198000000042;

    private async Task<Guid> AddProfileAsync(string name)
    {
        var added = await (await Client.PostAsJsonAsync("/api/profiles", new { Name = name })).Content
            .ReadFromJsonAsync<ProfileResponse>();
        return added!.Id;
    }

    private async Task<Guid> ViewedAsync() =>
        (await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles"))!.Single(p => p.Viewed).Id;

    private static ISteamSessionManager Session(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ISteamSessionManager>();

    [Test]
    public async Task OneProfilesSteamSession_LeavesTheOtherDisconnected()
    {
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");
        await Host.ConnectSteamAsync(ClientAppHost.SteamId, first);

        using var firstScope = Host.CreateScope(first);
        using var secondScope = Host.CreateScope(second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Session(firstScope).HasSessionAsync(), Is.True);
            Assert.That(await Session(secondScope).HasSessionAsync(), Is.False);
        }
    }

    // Invalidated first, so each answer is re-derived from that profile's own stored refresh token rather than served out
    // of the cache the store just filled - the cache being right proves nothing about where the token landed.
    [Test]
    public async Task TwoProfiles_HoldTwoSteamAccounts()
    {
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");
        await Host.ConnectSteamAsync(ClientAppHost.SteamId, first);
        await Host.ConnectSteamAsync(OtherSteamId, second);

        using var firstScope = Host.CreateScope(first);
        using var secondScope = Host.CreateScope(second);
        Session(firstScope).Invalidate();
        Session(secondScope).Invalidate();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Session(firstScope).GetSteamIdAsync(), Is.EqualTo(ClientAppHost.SteamId));
            Assert.That(await Session(secondScope).GetSteamIdAsync(), Is.EqualTo(OtherSteamId));
        }
    }

    [Test]
    public async Task TheSameProfile_GetsTheSameSteamSessionEveryTime()
    {
        var profileId = await ViewedAsync();

        using var first = Host.CreateScope(profileId);
        using var second = Host.CreateScope(profileId);

        Assert.That(Session(first), Is.SameAs(Session(second)));
    }

    // The wallet is not only a balance: it carries the account's price tick, fee split and listing minimum, so sharing one
    // would have a profile price its orders by another account's rules.
    [Test]
    public async Task EachProfile_ReadsItsOwnWallet()
    {
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");

        using (var scope = Host.CreateScope(first))
        {
            scope.ServiceProvider.GetRequiredService<SteamWalletCache>()
                .Set(new SteamWallet(18, 24700, 0.05m, 0.10m, 1, 100, 100, 100));
        }

        using var firstScope = Host.CreateScope(first);
        using var secondScope = Host.CreateScope(second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstScope.ServiceProvider.GetRequiredService<SteamWalletCache>().Last, Is.Not.Null);
            Assert.That(secondScope.ServiceProvider.GetRequiredService<SteamWalletCache>().Last, Is.Null);
        }
    }

    [Test]
    public async Task DeletingAProfile_DropsItsSteamSessionToo()
    {
        var second = await AddProfileAsync("Second");
        await Host.ConnectSteamAsync(OtherSteamId, second);

        await Client.DeleteAsync($"/api/profiles/{second}");
        using (var purge = Host.CreateScope())
        {
            await purge.ServiceProvider.GetRequiredService<DeletedProfilePurge>().RunAsync();
        }

        using var after = Host.CreateScope(second);
        Assert.That(await after.ServiceProvider.GetRequiredService<ISteamSessionManager>().GetSteamIdAsync(), Is.Null);
    }
}