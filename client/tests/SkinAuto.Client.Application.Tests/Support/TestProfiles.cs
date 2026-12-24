using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Startup;
using SkinAuto.Client.Domain.Accounts;

namespace SkinAuto.Client.Application.Tests.Support;

internal static class TestProfiles
{
    /// One profile, which is what the app looks like until the user adds a second - and the case where nothing the user
    /// sees is attributed to a profile at all.
    public static ProfileLabel Only() => Label(["Default"], viewing: 0);

    public static ProfileLabel Label(IReadOnlyList<string> names, int viewing)
    {
        var profiles = names.Select(name => Profile.Create(name, DateTimeOffset.UnixEpoch)).ToList();
        var store = new Mock<IProfileStore>();
        store.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(profiles);
        var scope = new ProfileScope();
        scope.SwitchTo(profiles[viewing].Id);
        return new ProfileLabel(store.Object, scope);
    }

    /// Clearance over a single profile held in memory, so a test reads back what the code under test persisted.
    public static TradeClearance Clearance(Profile profile)
    {
        var store = new Mock<IProfileStore>();
        store.Setup(s => s.FindAsync(profile.Id, It.IsAny<CancellationToken>())).ReturnsAsync(profile);
        var scope = new ProfileScope();
        scope.SwitchTo(profile.Id);
        return new TradeClearance(store.Object, scope);
    }

    public static StartupChecks FinishedStartup()
    {
        var startup = new StartupChecks();
        startup.Finish();
        return startup;
    }

    public static Profile NewProfile(bool tradesCleared)
    {
        var profile = Profile.Create("Default", DateTimeOffset.UnixEpoch);
        if (tradesCleared)
        {
            profile.ClearTrades();
        }

        return profile;
    }
}