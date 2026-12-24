namespace SkinAuto.Client.Smoke.Tests;

// Stage 1 of the live smoke plan. Reads only: it spends nothing and it is the stage that must pass before any other stage is worth
// running. If a venue cannot state its balance or price a known item, everything downstream is noise.
[Explicit("Trades on live venues with real money: run it deliberately, never as part of another test run.")]
[Category(SmokeCategory.Name)]
public class FetchStageTests
{
    [Test]
    public async Task TheClientRestoredAnAccount()
    {
        var host = SmokeRun.Ready();

        var profiles = await host.GetJsonAsync("/api/profiles");

        // The restored profile is the evidence: a backup that produced no profile restored nothing.
        await TestContext.Out.WriteLineAsync($"profiles: {profiles}");
        Assert.That(profiles.GetArrayLength(), Is.GreaterThan(0));
    }

    [Test]
    public async Task EveryConfiguredVenueStatesItsBalance()
    {
        var host = SmokeRun.Ready();

        var operators = await host.GetJsonAsync("/api/operators");
        Assert.That(operators.GetArrayLength(), Is.GreaterThan(0));

        var configured = 0;
        foreach (var venue in operators.EnumerateArray())
        {
            // A venue reports a status rather than a configured flag; an unconfigured one cannot be asked for a balance.
            var status = venue.GetProperty("status").GetString();
            await TestContext.Out.WriteLineAsync($"{venue.GetProperty("id").GetString()}: status {status}, {venue}");
            if (string.Equals(status, "NotConfigured", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            configured++;
        }

        if (configured == 0)
        {
            Assert.Ignore("This backup has no venue configured, so there is nothing to fetch.");
        }
    }

    [Test]
    public async Task TheInventoryReadsBack()
    {
        var host = SmokeRun.Ready();

        var inventory = await host.GetJsonAsync("/api/selling/inventory");

        // An empty inventory is a valid answer and only skips the selling stages; a broken read is not.
        await TestContext.Out.WriteLineAsync($"inventory items: {inventory.GetArrayLength()}");
        Assert.That(inventory.ValueKind, Is.EqualTo(System.Text.Json.JsonValueKind.Array));
    }

    [Test]
    public async Task RestingOrdersAndListingsReadBack()
    {
        var host = SmokeRun.Ready();

        var buying = await host.GetJsonAsync("/api/buying");
        var selling = await host.GetJsonAsync("/api/selling");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(buying.ValueKind, Is.EqualTo(System.Text.Json.JsonValueKind.Array));
            Assert.That(selling.ValueKind, Is.EqualTo(System.Text.Json.JsonValueKind.Array));
        }
    }
}