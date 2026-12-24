using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Sending;

// The ledger that stops a sold item being offered twice. It lived in memory, which meant a restart, a profile switch or a
// sign-out emptied it while the venue was still handing out the same delivery template - and the next pass minted a second
// live Steam offer for a copy already on its way to the buyer. Every test here reads back through a *new scope*, because
// that is what the process coming back up looks like from this class's point of view.
public class OutstandingDeliveriesTests : IntegrationTest
{
    private const long Asset = 987654321L;

    private async Task<T> InNewScopeAsync<T>(Func<OutstandingDeliveries, Task<T>> action)
    {
        using var scope = Host.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<OutstandingDeliveries>());
    }

    private async Task InNewScopeAsync(Func<OutstandingDeliveries, Task> action)
    {
        using var scope = Host.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<OutstandingDeliveries>());
    }

    [Test]
    public async Task RememberedOffer_IsFoundAgainByALaterScope()
    {
        var sentAt = DateTimeOffset.UtcNow;
        await InNewScopeAsync(o => o.RememberAsync([Asset], new TradeOfferId("99001"), sentAt));

        var live = await InNewScopeAsync(o => o.FindAsync([Asset]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(live, Is.Not.Null);
            Assert.That(live!.Offer.Value, Is.EqualTo("99001"));
            Assert.That(live.Confirmed, Is.False);
            Assert.That(live.IsStale(sentAt + OutstandingDeliveries.RetryAfter), Is.True);
        }
    }

    // Any asset in the draft being covered blocks the whole draft, so a template that regroups a buyer's purchases cannot
    // slip a second offer past on the asset that was recorded second.
    [Test]
    public async Task EveryAssetInTheOffer_IsRecorded()
    {
        await InNewScopeAsync(o => o.RememberAsync([Asset, Asset + 1], new TradeOfferId("99002"), DateTimeOffset.UtcNow));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await InNewScopeAsync(o => o.FindAsync([Asset])), Is.Not.Null);
            Assert.That(await InNewScopeAsync(o => o.FindAsync([Asset + 1])), Is.Not.Null);
        }
    }

    [Test]
    public async Task ConfirmedOffer_StaysOnRecordAsConfirmed()
    {
        await InNewScopeAsync(o => o.RememberAsync([Asset], new TradeOfferId("99003"), DateTimeOffset.UtcNow));
        await InNewScopeAsync(o => o.MarkConfirmedAsync([Asset]));

        Assert.That((await InNewScopeAsync(o => o.FindAsync([Asset])))!.Confirmed, Is.True);
    }

    // An asset nothing was ever sent for has no offer to call confirmed: inserting a row here would invent a delivery.
    [Test]
    public async Task ConfirmingAnAssetWithNoOffer_RecordsNothing()
    {
        await InNewScopeAsync(o => o.MarkConfirmedAsync([Asset]));

        Assert.That(await InNewScopeAsync(o => o.FindAsync([Asset])), Is.Null);
    }

    [Test]
    public async Task ForgottenAsset_IsSendableAgain()
    {
        await InNewScopeAsync(o => o.RememberAsync([Asset], new TradeOfferId("99004"), DateTimeOffset.UtcNow));
        await InNewScopeAsync(o => o.ForgetAsync([Asset]));

        Assert.That(await InNewScopeAsync(o => o.FindAsync([Asset])), Is.Null);
    }

    // The backoff is the other half: without it a restart turned a standing refusal into a fresh notification every cycle.
    [Test]
    public async Task RefusedAsset_IsStillCoolingDownInALaterScope()
    {
        var at = DateTimeOffset.UtcNow;
        await InNewScopeAsync(o => o.RememberRefusalAsync([Asset], at));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await InNewScopeAsync(o => o.RefusedRecentlyAsync([Asset], at)), Is.True);
            Assert.That(
                await InNewScopeAsync(o => o.RefusedRecentlyAsync([Asset], at + OutstandingDeliveries.FailureBackoff)),
                Is.False);
        }
    }

    // A row outliving its sale is harmless; one per item ever sold is not. Nothing reports that a sale finished - the venue
    // simply stops listing it - so age is the only thing that can retire a row.
    [Test]
    public async Task RowsOlderThanRetention_AreDroppedOnTheNextWrite()
    {
        var ancient = DateTimeOffset.UtcNow - TimeSpan.FromDays(40);
        await InNewScopeAsync(o => o.RememberAsync([Asset], new TradeOfferId("99005"), ancient));

        await InNewScopeAsync(o => o.RememberAsync([Asset + 1], new TradeOfferId("99006"), DateTimeOffset.UtcNow));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await InNewScopeAsync(o => o.FindAsync([Asset])), Is.Null);
            Assert.That(await InNewScopeAsync(o => o.FindAsync([Asset + 1])), Is.Not.Null);
        }
    }
}