using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Profiles;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Profiles;

// Phase 1 kept two profiles' rows apart; this keeps their running state apart. The books, schedules and bot state were
// singletons when an account had one profile, and a singleton shared between two profiles is one bidding with the
// other's ledger.
public class ProfileRuntimeTests : IntegrationTest
{
    private static readonly ItemKey Key = new(OperatorId.Tm, "AK-47 | Redline (Field-Tested)", "Cs2");

    private async Task<Guid> AddProfileAsync(string name)
    {
        var added = await (await Client.PostAsJsonAsync("/api/profiles", new { Name = name })).Content
            .ReadFromJsonAsync<ProfileResponse>();
        return added!.Id;
    }

    private async Task<Guid> ViewedAsync() =>
        (await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles"))!.Single(p => p.Viewed).Id;

    private IServiceScope ScopeFor(Guid profileId)
    {
        var scope = Host.CreateScope();
        scope.ServiceProvider.GetRequiredService<ProfileScope>().SwitchTo(profileId);
        return scope;
    }

    [Test]
    public async Task EachProfile_HasItsOwnBotState()
    {
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");

        using (var scope = ScopeFor(first))
        {
            scope.ServiceProvider.GetRequiredService<IBotState>().StartBuying();
        }

        using (var firstScope = ScopeFor(first))
        using (var secondScope = ScopeFor(second))
        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstScope.ServiceProvider.GetRequiredService<IBotState>().Current.Buying, Is.True);
            Assert.That(secondScope.ServiceProvider.GetRequiredService<IBotState>().Current.Buying, Is.False);
        }
    }

    // The ledger is what the bot cancels against. Sharing it would have one profile retire an order it never placed.
    [Test]
    public async Task EachProfile_HasItsOwnOrderLedger()
    {
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");

        using (var scope = ScopeFor(first))
        {
            scope.ServiceProvider.GetRequiredService<LiveOrderBook>().Set(Key, 10m, 1);
        }

        using (var firstScope = ScopeFor(first))
        using (var secondScope = ScopeFor(second))
        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstScope.ServiceProvider.GetRequiredService<LiveOrderBook>().Get(Key), Is.Not.Null);
            Assert.That(secondScope.ServiceProvider.GetRequiredService<LiveOrderBook>().Get(Key), Is.Null);
        }
    }

    // Asking twice inside one profile has to give the same instance, or the "ledger" is a new empty one every time.
    [Test]
    public async Task TheSameProfile_GetsTheSameInstanceEveryTime()
    {
        var profileId = await ViewedAsync();

        using var first = ScopeFor(profileId);
        using var second = ScopeFor(profileId);

        Assert.That(
            first.ServiceProvider.GetRequiredService<LiveOrderBook>(),
            Is.SameAs(second.ServiceProvider.GetRequiredService<LiveOrderBook>()));
    }

    [Test]
    public async Task DeletingAProfile_DropsItsRunningStateToo()
    {
        var second = await AddProfileAsync("Second");
        using (var scope = ScopeFor(second))
        {
            scope.ServiceProvider.GetRequiredService<LiveOrderBook>().Set(Key, 10m, 1);
        }

        await Client.DeleteAsync($"/api/profiles/{second}");

        using var after = ScopeFor(second);
        Assert.That(after.ServiceProvider.GetRequiredService<LiveOrderBook>().Get(Key), Is.Null);
    }

    // Signing out must not leave one account's ledgers in memory for the next account to inherit.
    [Test]
    public async Task SigningOut_DropsEveryProfilesState()
    {
        var profileId = await ViewedAsync();
        using (var scope = ScopeFor(profileId))
        {
            scope.ServiceProvider.GetRequiredService<LiveOrderBook>().Set(Key, 10m, 1);
        }

        Host.Services.GetRequiredService<ProfileServices>().Clear();

        using var after = ScopeFor(profileId);
        Assert.That(after.ServiceProvider.GetRequiredService<LiveOrderBook>().Get(Key), Is.Null);
    }
}