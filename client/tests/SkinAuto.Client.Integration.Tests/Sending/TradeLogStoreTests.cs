using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Sending;

public class TradeLogStoreTests : IntegrationTest
{
    private static ITradeLogStore Store(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ITradeLogStore>();

    private static TradeLog Log(string offerId, string status, string? resolution = null) => new()
    {
        TradeOfferId = offerId,
        Partner = "bot1",
        Direction = "in",
        Operator = OperatorId.Tm,
        Status = status,
        Resolution = resolution,
        UpdatedAt = DateTimeOffset.UtcNow,
    };

    [Test]
    public async Task Upsert_SameOfferId_IsIdempotent_AndUpdatesStatusAndResolution()
    {
        using var scope = Host.CreateScope();
        await Store(scope).UpsertAsync(Log("777", TradeStatus.UnmatchedHeld));
        await Store(scope).UpsertAsync(Log("777", TradeStatus.Confirmed, TradeResolution.Manual));

        var all = await Store(scope).ListAsync();

        Assert.That(all, Has.Count.EqualTo(1));
        Assert.That(all[0].Status, Is.EqualTo(TradeStatus.Confirmed));
        Assert.That(all[0].Resolution, Is.EqualTo(TradeResolution.Manual));
    }

    // The order the log showed: a poll cycle lists the confirmation, the user approves it, and the cycle - held up on a slow
    // venue - then writes what it decided before the approval.
    [Test]
    public async Task Upsert_StaleHoldAfterTheUserApproved_LeavesTheApproval()
    {
        using var scope = Host.CreateScope();
        await Store(scope).UpsertAsync(Log("777", TradeStatus.UnmatchedHeld));
        await Store(scope).UpsertAsync(Log("777", TradeStatus.Confirmed, TradeResolution.Manual));

        await Store(scope).UpsertAsync(Log("777", TradeStatus.UnmatchedHeld));
        await Store(scope).UpsertAsync(Log("777", TradeStatus.Expired));

        var row = (await Store(scope).ListAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Status, Is.EqualTo(TradeStatus.Confirmed));
            Assert.That(row.Resolution, Is.EqualTo(TradeResolution.Manual));
        }
    }

    [Test]
    public async Task Upsert_HoldAfterAManualApprovalFailed_HoldsItAgain()
    {
        using var scope = Host.CreateScope();
        await Store(scope).UpsertAsync(Log("777", TradeStatus.Failed, TradeResolution.Manual));

        await Store(scope).UpsertAsync(Log("777", TradeStatus.UnmatchedHeld));

        Assert.That((await Store(scope).ListAsync()).Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    [Test]
    public async Task SetStatus_AfterTheUserAnswered_LeavesTheAnswer()
    {
        using var scope = Host.CreateScope();
        await Store(scope).UpsertAsync(Log("777", TradeStatus.Cancelled, TradeResolution.Manual));

        await Store(scope).SetStatusAsync("777", TradeStatus.AwaitingConfirm);

        Assert.That((await Store(scope).ListAsync()).Single().Status, Is.EqualTo(TradeStatus.Cancelled));
    }

    // The delivery loop learns the status of a trade it can say nothing new about - it must not paint the placeholder
    // headline back over the persona and avatar Steam already gave us for the same offer.
    [Test]
    public async Task SetStatus_ChangesOnlyTheStatus()
    {
        using var scope = Host.CreateScope();
        var rich = Log("777", TradeStatus.Failed, TradeResolution.Auto);
        rich.Headline = "sixtiesinsects9x";
        rich.Icon = "avatar";
        await Store(scope).UpsertAsync(rich);

        await Store(scope).SetStatusAsync("777", TradeStatus.AwaitingConfirm);

        var row = (await Store(scope).ListAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Status, Is.EqualTo(TradeStatus.AwaitingConfirm));
            Assert.That(row.Headline, Is.EqualTo("sixtiesinsects9x"));
            Assert.That(row.Icon, Is.EqualTo("avatar"));
        }
    }

    // A status for an offer nothing was ever logged about is nothing to write: the row is created when the offer is.
    [Test]
    public async Task SetStatus_ForAnOfferWithNoRow_WritesNothing()
    {
        using var scope = Host.CreateScope();

        await Store(scope).SetStatusAsync("777", TradeStatus.AwaitingConfirm);

        Assert.That(await Store(scope).ListAsync(), Is.Empty);
    }

    [Test]
    public async Task List_ReturnsRecordedTrades()
    {
        using var scope = Host.CreateScope();
        await Store(scope).UpsertAsync(Log("777", TradeStatus.Confirmed));
        await Store(scope).UpsertAsync(Log("888", TradeStatus.UnmatchedHeld));

        var all = await Store(scope).ListAsync();

        Assert.That(all.Select(t => t.TradeOfferId), Is.EquivalentTo(["777", "888"]));
    }
}