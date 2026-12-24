using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Integration.Tests.Platform;

public class BotStateTests
{
    // There is one bot state per profile now, so it comes out of a scope that has one rather than off the root.
    private static IBotState Create()
    {
        var scope = new ServiceCollection().AddClientApplication().BuildServiceProvider().CreateScope();
        scope.ServiceProvider.GetRequiredService<ProfileScope>().SwitchTo(Guid.NewGuid());
        return scope.ServiceProvider.GetRequiredService<IBotState>();
    }

    [Test]
    public void StartBuying_RaisesChanged_AndUpdatesCurrent()
    {
        var state = Create();
        var raised = 0;
        state.Changed += () => raised++;

        state.StartBuying();

        Assert.That(raised, Is.EqualTo(1));
        Assert.That(state.Current.Buying, Is.True);
        Assert.That(state.Current.Selling, Is.False);
    }

    [Test]
    public void StartSelling_RaisesChanged_AndUpdatesCurrent()
    {
        var state = Create();
        var raised = 0;
        state.Changed += () => raised++;

        state.StartSelling();

        Assert.That(raised, Is.EqualTo(1));
        Assert.That(state.Current.Selling, Is.True);
        Assert.That(state.Current.Buying, Is.False);
    }

    // A stopped bot reports nothing about any venue: there is no pass to have succeeded or failed.
    [Test]
    public void ActivityFor_WhenNotTrading_IsIdle()
    {
        Assert.That(Create().ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Idle));
    }

    // Starting, not working: the bot is on but this venue has not completed a pass, and claiming otherwise would be a
    // report nothing has earned yet.
    [Test]
    public void ActivityFor_BeforeTheFirstPass_IsStarting()
    {
        var state = Create();
        state.StartBuying();

        Assert.That(state.ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Starting));
    }

    [Test]
    public void ActivityFor_AfterAPassGoesThrough_IsWorking()
    {
        var state = Create();
        state.StartBuying();

        state.ReportVenuePassed(OperatorId.Tm);

        Assert.That(state.ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Working));
    }

    // A first successful pass is not a recovery, so nothing is logged for it.
    [Test]
    public void ReportVenuePassed_WithoutAPrecedingFailure_IsNotARecovery()
    {
        var state = Create();
        state.StartBuying();

        Assert.That(state.ReportVenuePassed(OperatorId.Tm), Is.False);
    }

    // Restarting puts a venue back to starting: the last run's success says nothing about this one.
    [Test]
    public void StoppingEverything_ForgetsThatAVenueHadBeenReached()
    {
        var state = Create();
        state.StartBuying();
        state.ReportVenuePassed(OperatorId.Tm);

        state.StopBuying();
        state.StartBuying();

        Assert.That(state.ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Starting));
    }

    [Test]
    public void ReportVenueFailed_RaisesChanged_AndReportsFailing()
    {
        var state = Create();
        state.StartBuying();
        var raised = 0;
        state.Changed += () => raised++;

        state.ReportVenuePassed(OperatorId.Tm);
        state.ReportVenueFailed(OperatorId.Tm);
        var newlyFailing = state.ReportVenueFailed(OperatorId.Tm);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(newlyFailing, Is.True);
            Assert.That(raised, Is.EqualTo(1));
            Assert.That(state.ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Failing));
        }
    }

    // The transition is what gets logged, so a venue down for an hour must be one row rather than one per tick.
    [Test]
    public void ReportVenueFailed_Again_IsNotANewFailure()
    {
        var state = Create();
        state.StartBuying();
        state.ReportVenueFailed(OperatorId.Tm);
        state.ReportVenueFailed(OperatorId.Tm);

        Assert.That(state.ReportVenueFailed(OperatorId.Tm), Is.False);
    }

    // The fix for a real report: one 502 from the market aborted a pass, the next pass 15s later succeeded, and the
    // user was shown "$0.00 Market unreachable" for a blip they could not act on.
    [Test]
    public void ReportVenueFailed_Once_IsNotYetUnreachable()
    {
        var state = Create();
        state.StartBuying();
        state.ReportVenuePassed(OperatorId.Tm);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.ReportVenueFailed(OperatorId.Tm), Is.False);
            Assert.That(state.ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Working));
        }
    }

    // The streak must be consecutive, or an alternating market still trips the threshold eventually.
    [Test]
    public void ReportVenueFailed_WithASuccessBetween_NeverBecomesUnreachable()
    {
        var state = Create();
        state.StartBuying();

        state.ReportVenueFailed(OperatorId.Tm);
        state.ReportVenuePassed(OperatorId.Tm);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.ReportVenueFailed(OperatorId.Tm), Is.False);
            Assert.That(state.ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Working));
        }
    }

    [Test]
    public void ReportVenueHealthy_AfterAFailure_ReportsTheRecoveryOnce()
    {
        var state = Create();
        state.StartBuying();
        state.ReportVenueFailed(OperatorId.Tm);
        state.ReportVenueFailed(OperatorId.Tm);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.ReportVenuePassed(OperatorId.Tm), Is.True);
            Assert.That(state.ReportVenuePassed(OperatorId.Tm), Is.False);
            Assert.That(state.ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Working));
        }
    }

    // One venue failing says nothing about another: they are separate markets reached separately.
    [Test]
    public void ReportVenueFailed_LeavesTheOtherVenueWorking()
    {
        var state = Create();
        state.StartBuying();

        state.ReportVenueFailed(OperatorId.Tm);

        Assert.That(state.ActivityFor(OperatorId.Steam), Is.EqualTo(VenueActivity.Starting));
    }

    [Test]
    public void RecordListing_RaisesChanged_AndStampsLastEvent()
    {
        var state = Create();
        var raised = 0;
        state.Changed += () => raised++;

        state.RecordListing();

        Assert.That(raised, Is.EqualTo(1));
        Assert.That(state.Current.LastEventAt, Is.Not.Null);
    }

    // Selling on alone still counts as trading, so the failure the buy sweep found is still worth reporting.
    [Test]
    public void StoppingOneHalf_KeepsAFailureWhileTheOtherRuns()
    {
        var state = Create();
        state.StartBuying();
        state.StartSelling();
        state.ReportVenueFailed(OperatorId.Tm);
        state.ReportVenueFailed(OperatorId.Tm);

        state.StopBuying();

        Assert.That(state.ActivityFor(OperatorId.Tm), Is.EqualTo(VenueActivity.Failing));
    }
}