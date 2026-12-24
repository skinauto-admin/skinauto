using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Infrastructure.Persistence;

namespace SkinAuto.Client.Integration.Tests.Steam;

public class SteamConfirmationsTests : SteamTestBase
{
    private async Task LinkSessionAsync()
    {
        await StoreSecretAsync(SecretNames.SteamMobileRefreshToken, FakeSteamApiHandler.MakeJwt(Steam.SteamId));
        await StoreSecretAsync(SecretNames.SteamIdentitySecret, Convert.ToBase64String(Steam.IdentitySecret));
        await StoreSecretAsync(SecretNames.SteamDeviceId, "android:test");
        await SeedAuthenticatorRowAsync(backupsAcknowledged: true);
    }

    private async Task<T> WithConfirmationsAsync<T>(Func<ISteamConfirmations, Task<T>> action)
    {
        using var scope = NewScope();
        return await action(scope.ServiceProvider.GetRequiredService<ISteamConfirmations>());
    }

    // A rejected list must not look like an empty one: the coordinator retires held rows that stop appearing.
    [Test]
    public async Task FetchPending_WhenSteamRejectsTheList_IsNull()
    {
        await LinkSessionAsync();
        Community.ListSuccess = false;

        Assert.That(await WithConfirmationsAsync(c => c.FetchPendingAsync()), Is.Null);
    }

    [Test]
    public async Task IsReady_WhenLinkedWithSecrets_True()
    {
        await LinkSessionAsync();

        Assert.That(await WithConfirmationsAsync(c => c.IsReadyAsync()), Is.True);
    }

    [Test]
    public async Task IsReady_WhenNotLinked_False()
    {
        Assert.That(await WithConfirmationsAsync(c => c.IsReadyAsync()), Is.False);
    }

    [Test]
    public async Task IsReady_WhenBackupsNotAcknowledged_False()
    {
        await StoreSecretAsync(SecretNames.SteamMobileRefreshToken, FakeSteamApiHandler.MakeJwt(Steam.SteamId));
        await StoreSecretAsync(SecretNames.SteamIdentitySecret, Convert.ToBase64String(Steam.IdentitySecret));
        await StoreSecretAsync(SecretNames.SteamDeviceId, "android:test");
        await SeedAuthenticatorRowAsync(backupsAcknowledged: false);

        Assert.That(await WithConfirmationsAsync(c => c.IsReadyAsync()), Is.False);
    }

    [Test]
    public async Task FetchPending_MapsConfirmations()
    {
        await LinkSessionAsync();
        Community.Pending.Add(new FakeSteamCommunityHandler.PendingConf("cid1", 2, "777", "nonce1"));

        var pending = await WithConfirmationsAsync(c => c.FetchPendingAsync());

        Assert.That(pending, Has.Count.EqualTo(1));
        Assert.That(pending[0].Id, Is.EqualTo("cid1"));
        Assert.That(pending[0].CreatorId, Is.EqualTo("777"));
        Assert.That(pending[0].Type, Is.EqualTo(SteamConfirmationType.Trade));
    }

    [Test]
    public async Task FetchPending_WhenNotReady_IsNull()
    {
        Community.Pending.Add(new FakeSteamCommunityHandler.PendingConf("cid1", 2, "777", "nonce1"));

        var pending = await WithConfirmationsAsync(c => c.FetchPendingAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pending, Is.Null);
            Assert.That(Community.CallsTo("getlist"), Is.EqualTo(0));
        }
    }

    [Test]
    public async Task Confirm_SendsAllowOp()
    {
        await LinkSessionAsync();
        var conf = new PendingConfirmation("cid1", SteamConfirmationType.Trade, "777", "nonce1");

        var ok = await WithConfirmationsAsync(c => c.ConfirmAsync(conf));

        Assert.That(ok, Is.True);
        Assert.That(Community.CallsTo("ajaxop"), Is.EqualTo(1));
    }

    [Test]
    public async Task Confirm_WhenSteamRejects_ReturnsFalse()
    {
        await LinkSessionAsync();
        Community.ConfirmResult = false;
        var conf = new PendingConfirmation("cid1", SteamConfirmationType.Trade, "777", "nonce1");

        Assert.That(await WithConfirmationsAsync(c => c.ConfirmAsync(conf)), Is.False);
    }

    [Test]
    public async Task Deny_SendsCancelOp()
    {
        await LinkSessionAsync();
        var conf = new PendingConfirmation("cid1", SteamConfirmationType.Trade, "777", "nonce1");

        var ok = await WithConfirmationsAsync(c => c.DenyAsync(conf));

        Assert.That(ok, Is.True);
        Assert.That(Community.CallsTo("ajaxop"), Is.EqualTo(1));
        Assert.That(Community.LastOp, Is.EqualTo("cancel"));
    }
}