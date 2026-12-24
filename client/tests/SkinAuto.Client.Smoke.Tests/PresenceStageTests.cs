namespace SkinAuto.Client.Smoke.Tests;

// The one thing a mocked market cannot prove: that the token this app hands market.csgo.com is one the market accepts. Steam
// stopped answering ajaxgetasyncconfig with a token once already, and every stub kept passing while the real account stayed
// offline.
// Spends nothing - the presence worker pings configured venues whether or not the bot is trading.
[Explicit("Talks to live venues. Spends nothing, but it needs a restored account.")]
[Category(SmokeCategory.FreeName)]
public class PresenceStageTests
{
    // The presence worker pings every 30 seconds; a few rounds covers a slow first renewal of the Steam session.
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(3);

    // "Ready" alone proves nothing: a venue that has not been pinged yet is ready too. The activity row is written only once
    // market.csgo.com answered the ping with online, which is the evidence it accepted the token.
    [Test]
    public async Task MarketComPutsTheAccountOnline()
    {
        var host = SmokeRun.Ready();
        var deadline = DateTimeOffset.UtcNow + Window;
        var wentOnline = false;
        while (!wentOnline && DateTimeOffset.UtcNow < deadline)
        {
            var activity = await host.GetJsonAsync("/api/bot/purchases");
            wentOnline = activity.EnumerateArray().Any(row =>
                row.GetProperty("status").GetString() == "went_online"
                && string.Equals(row.GetProperty("operator").GetString(), "tm", StringComparison.OrdinalIgnoreCase));
            if (!wentOnline)
            {
                await Task.Delay(TimeSpan.FromSeconds(5));
            }
        }

        var tm = SmokeRun.Venue(await host.GetJsonAsync("/api/operators"), "tm");
        var problems = tm.GetProperty("problems").EnumerateArray().Select(p => p.GetProperty("messageKey").GetString()).ToList();
        await TestContext.Out.WriteLineAsync(
            $"tm went online: {wentOnline}, status {tm.GetProperty("status").GetString()}, problems [{string.Join(", ", problems)}]");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(wentOnline, Is.True);
            Assert.That(problems, Has.None.EqualTo("operators.tm.noSteamToken"));
            Assert.That(problems, Has.None.EqualTo("operators.tm.pingRejected"));
        }
    }
}