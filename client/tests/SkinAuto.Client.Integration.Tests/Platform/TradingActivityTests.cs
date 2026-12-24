using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;

namespace SkinAuto.Client.Integration.Tests.Platform;

// The tray shows one icon for an app that trades several profiles at once, so this is what decides whether it is green.
public class TradingActivityTests
{
    private static (ServiceProvider Root, Func<Guid, IBotState> StateFor) Build()
    {
        var root = new ServiceCollection().AddClientApplication().BuildServiceProvider();

        IBotState StateFor(Guid profileId)
        {
            var scope = root.CreateScope();
            scope.ServiceProvider.GetRequiredService<ProfileScope>().SwitchTo(profileId);
            return scope.ServiceProvider.GetRequiredService<IBotState>();
        }

        return (root, StateFor);
    }

    [Test]
    public void AnyTrading_WithNoProfileStarted_IsFalse()
    {
        var (root, _) = Build();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.GetRequiredService<TradingActivity>().AnyTrading, Is.False);
            Assert.That(root.GetRequiredService<TradingActivity>().State, Is.EqualTo(TrayState.Idle));
        }
    }

    [Test]
    public void AnyTrading_WhenOneProfileBuys_IsTrue()
    {
        var (root, stateFor) = Build();
        var activity = root.GetRequiredService<TradingActivity>();

        stateFor(Guid.NewGuid()).StartBuying();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(activity.AnyTrading, Is.True);
            Assert.That(activity.State, Is.EqualTo(TrayState.Running));
        }
    }

    // The icon answers for the whole app, so one profile stopping while another still runs must not grey it out.
    [Test]
    public void AnyTrading_WhenOneOfTwoStops_StaysTrue()
    {
        var (root, stateFor) = Build();
        var first = stateFor(Guid.NewGuid());
        var second = stateFor(Guid.NewGuid());
        first.StartBuying();
        second.StartSelling();

        first.StopBuying();

        Assert.That(root.GetRequiredService<TradingActivity>().AnyTrading, Is.True);
    }

    [Test]
    public void AnyTrading_WhenTheLastProfileStops_IsFalseAgain()
    {
        var (root, stateFor) = Build();
        var state = stateFor(Guid.NewGuid());
        state.StartSelling();

        state.StopSelling();

        Assert.That(root.GetRequiredService<TradingActivity>().AnyTrading, Is.False);
    }

    [Test]
    public void Changed_FiresOnTheTransition()
    {
        var (root, stateFor) = Build();
        var activity = root.GetRequiredService<TradingActivity>();
        var raised = 0;
        activity.Changed += () => raised++;

        stateFor(Guid.NewGuid()).StartBuying();

        Assert.That(raised, Is.EqualTo(1));
    }

    // The underlying states move on every listing and every venue pass. Redrawing the icon for those would be churn
    // nobody can see, so only a change to the app-wide answer counts.
    [Test]
    public void Changed_DoesNotFireWhenTheAnswerIsUnchanged()
    {
        var (root, stateFor) = Build();
        var state = stateFor(Guid.NewGuid());
        state.StartBuying();
        var activity = root.GetRequiredService<TradingActivity>();
        var raised = 0;
        activity.Changed += () => raised++;

        state.RecordListing();
        state.StartSelling();

        Assert.That(raised, Is.Zero);
    }

    // Deleting the profile that was trading drops its state without anything raising Changed, so the flip to "nothing is
    // trading" has no other way to arrive: the icon stayed green with nothing behind it.
    [Test]
    public void Changed_FiresWhenTheOnlyTradingProfileIsDeleted()
    {
        var (root, stateFor) = Build();
        var profile = Guid.NewGuid();
        stateFor(profile).StartBuying();
        var activity = root.GetRequiredService<TradingActivity>();
        var raised = 0;
        activity.Changed += () => raised++;

        root.GetRequiredService<ProfileServices>().Forget(profile);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(raised, Is.EqualTo(1));
            Assert.That(activity.AnyTrading, Is.False);
            Assert.That(activity.State, Is.EqualTo(TrayState.Idle));
        }
    }

    // Signing out drops every profile at once, which is the same hazard with nothing left to recover the answer.
    [Test]
    public void Changed_FiresWhenSigningOutDropsEveryProfile()
    {
        var (root, stateFor) = Build();
        stateFor(Guid.NewGuid()).StartSelling();
        var activity = root.GetRequiredService<TradingActivity>();
        var raised = 0;
        activity.Changed += () => raised++;

        root.GetRequiredService<ProfileServices>().Clear();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(raised, Is.EqualTo(1));
            Assert.That(activity.AnyTrading, Is.False);
        }
    }

    // A drop that changes nothing must stay as quiet as any other non-transition.
    [Test]
    public void Changed_DoesNotFireWhenTheDroppedProfileWasNotTrading()
    {
        var (root, stateFor) = Build();
        var idle = Guid.NewGuid();
        stateFor(idle);
        var activity = root.GetRequiredService<TradingActivity>();
        var raised = 0;
        activity.Changed += () => raised++;

        root.GetRequiredService<ProfileServices>().Forget(idle);

        Assert.That(raised, Is.Zero);
    }

    [Test]
    public void Changed_FiresAgainWhenTradingStops()
    {
        var (root, stateFor) = Build();
        var state = stateFor(Guid.NewGuid());
        state.StartBuying();
        var activity = root.GetRequiredService<TradingActivity>();
        var raised = 0;
        activity.Changed += () => raised++;

        state.StopBuying();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(raised, Is.EqualTo(1));
            Assert.That(activity.State, Is.EqualTo(TrayState.Idle));
        }
    }
}