using System.Text.Json;

namespace SkinAuto.Client.Smoke.Tests;

// One live client per run: starting it restores packages, runs migrations and signs into Steam from the backup, and Steam
// rate-limits an account that reconnects repeatedly. Stages share the host and clean up what they create.
[SetUpFixture]
public class SmokeRun
{
    internal static SmokeHost? Host { get; private set; }
    internal static SmokeLedger Ledger { get; private set; } = null!;
    internal static bool Restored { get; private set; }

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        var backup = SmokeSettings.Backup();
        if (backup is null)
        {
            // Not a failure: without an account this suite has nothing to smoke-test. Every stage reports itself skipped.
            return;
        }

        if (string.IsNullOrEmpty(SmokeSettings.Passphrase()))
        {
            // Skipped rather than failed: a backup without its passphrase is a missing input, not a broken product.
            return;
        }

        Host = await SmokeHost.StartAsync();
        try
        {
            await Host.RestoreAsync(backup);
            await Host.ClearTradingListsAsync();
            await Host.AcceptSteamTradingTermsAsync();
            await Host.DetectVenueCurrenciesAsync();
            await Host.EnableVerboseActivityAsync();
        }
        catch
        {
            // Whatever went wrong, the explanation is in the client's log rather than in the HTTP body it returned.
            Host.KeepDataDirectory = true;
            throw;
        }

        Ledger = new SmokeLedger(Host);
        Restored = true;
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        if (Restored)
        {
            await Ledger.CleanUpAsync();
            foreach (var spent in Ledger.Spent)
            {
                await TestContext.Out.WriteLineAsync($"SPENT: {spent}");
            }
        }

        var leaks = Restored ? Ledger.Leaks : [];

        // Disposed even when setup failed: the client holds a single-instance mutex, so an undisposed host locks every later
        // run out of starting at all - silently, because Program returns without logging when it cannot take that mutex.
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }

        // Raised after the host is down so the report survives whatever the stages did. A leak means this run left something
        // bidding or listed on a real account, which matters more than any stage's verdict.
        Assert.That(leaks, Is.Empty);
    }

    // A stage that cannot run says so out loud. NUnit reports this as skipped rather than passed, which is the whole point:
    // a green run that quietly did nothing would be believed.
    internal static SmokeHost Ready()
    {
        if (!Restored)
        {
            Assert.Ignore($"No account: set {SmokeSettings.BackupVariable} to a base64 device backup.");
        }

        return Host!;
    }

    internal static JsonElement Venue(JsonElement operators, string id)
    {
        foreach (var venue in operators.EnumerateArray())
        {
            if (string.Equals(venue.GetProperty("id").GetString(), id, StringComparison.OrdinalIgnoreCase))
            {
                return venue;
            }
        }

        Assert.Ignore($"{id} is not configured in this backup.");
        return default;
    }
}