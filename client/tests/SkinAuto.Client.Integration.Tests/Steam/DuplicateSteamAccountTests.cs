using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Custody;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Steam;

// One Steam account belongs to one profile. Two profiles trading it would bid against each other over one inventory,
// double-list the same item and fight over presence, each keeping its own ledger and neither aware of the other - a
// silent, expensive failure. Sign-in is where the app first learns whose account it is, so sign-in is where it refuses.
public class DuplicateSteamAccountTests : SteamTestBase
{
    [Test]
    public async Task PollLogin_IntoAProfileWhoseAccountAnotherProfileAlreadyHolds_IsRefused()
    {
        await SignInAsync(ViewedProfile());
        var second = AddProfile("Second");

        var poll = await SignInAsync(second);

        Assert.That(poll.Refused, Does.Contain("Default"));
        Assert.That(poll.Completed, Is.False);
        Assert.That(await HasSessionAsync(second), Is.False);
    }

    // An authenticator outlives the session that linked it, and its revocation code is what makes the profile the one
    // holding that account - so a lapsed session must not read as a free Steam account.
    [Test]
    public async Task PollLogin_WhenAnotherProfilesAuthenticatorHoldsTheAccount_IsRefusedWithNoLiveSession()
    {
        var second = AddProfile("Second");
        await LinkAuthenticatorAsync(second, Steam.SteamId);

        var poll = await SignInAsync(ViewedProfile());

        Assert.That(poll.Refused, Does.Contain("Second"));
    }

    [Test]
    public async Task PollLogin_WhenAnotherProfileHoldsADifferentAccount_Completes()
    {
        await SignInAsync(ViewedProfile());
        var second = AddProfile("Second");
        Steam.SteamId = 76561198000000001UL;

        var poll = await SignInAsync(second);

        Assert.That(poll.Completed, Is.True);
        Assert.That(await HasSessionAsync(second), Is.True);
    }

    // Signing in again where the account already lives is how a user replaces an expired session, not a second claim.
    [Test]
    public async Task PollLogin_AsTheSameAccountIntoTheProfileHoldingIt_Completes()
    {
        var profileId = ViewedProfile();
        await SignInAsync(profileId);

        var poll = await SignInAsync(profileId);

        Assert.That(poll.Completed, Is.True);
    }

    private Guid ViewedProfile()
    {
        using var scope = NewScope();
        return scope.ServiceProvider.GetRequiredService<ProfileScope>().Require();
    }

    private Guid AddProfile(string name)
    {
        using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        var profile = Profile.Create(name, DateTimeOffset.UtcNow);
        db.Profiles.Add(profile);
        db.SaveChanges();
        return profile.Id;
    }

    private IServiceScope ScopeFor(Guid profileId)
    {
        var scope = NewScope();
        scope.ServiceProvider.GetRequiredService<ProfileScope>().SwitchTo(profileId);
        return scope;
    }

    private async Task<SteamLoginPoll> SignInAsync(Guid profileId)
    {
        using var scope = ScopeFor(profileId);
        var authenticator = scope.ServiceProvider.GetRequiredService<ISteamAuthenticator>();
        await authenticator.BeginQrLoginAsync();
        Steam.LoginApproved = true;
        return await authenticator.PollLoginAsync();
    }

    private async Task<bool> HasSessionAsync(Guid profileId)
    {
        using var scope = ScopeFor(profileId);
        return await scope.ServiceProvider.GetRequiredService<ISteamSessionManager>().HasSessionAsync();
    }

    private async Task LinkAuthenticatorAsync(Guid profileId, ulong steamId)
    {
        using var scope = ScopeFor(profileId);
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        db.SteamAuthenticators.Add(SteamAuthenticator.Link(steamId, backupsAcknowledged: true, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }
}