using System.Text.Json;

namespace SkinAuto.Client.Smoke.Tests;

// The money-free half of the live smoke plan. Same live client, same real venues, same coordinators - but with dry run on, so the pass
// decides everything and writes nothing. That is what makes it runnable as often as you like: no spend cap, no confirmation
// variable, and deliberately no SmokeSpend.Allow anywhere below.
//
// What it buys over the mocked integration tests is the part a stub cannot fake: real prices, real books, the real rate
// limiter, and dozens of items going through the whole pipeline at once. What the integration tests cover and this cannot
// is exact numbers - a live book moves between runs, so these stages assert shape and completeness, never a price.
[Explicit("Talks to live venues. Spends nothing, but it is slow and needs a restored account.")]
[Category(SmokeCategory.FreeName)]
public class DryRunStageTests
{
    // Dozens, capped by what the account actually owns. Items come from inventory because those are known to exist and to
    // trade on this venue; inventing hash names would test the 404 path instead of the pipeline.
    private const int Wanted = 24;

    private static readonly TimeSpan PassWindow = TimeSpan.FromMinutes(3);

    // Dry run is client-wide and the client outlives this class: left on, every later stage only simulated - on 2026-10-02
    // both sell stages logged a listing that never reached either venue. The lists go first, or switching it off would trade
    // them for real.
    [TearDown]
    public async Task LeaveTheClientLiveAndEmptyAsync()
    {
        var host = SmokeRun.Ready();
        using var buying = await host.PostAsync("/api/bot/buying/stop");
        using var selling = await host.PostAsync("/api/bot/selling/stop");
        await host.ClearTradingListsAsync();
        using var live = await host.PostAsync("/api/bot/dry-run", new { enabled = false });
        Assert.That(live.IsSuccessStatusCode, Is.True);
    }

    [Test]
    public async Task DryRunCanBeTurnedOnAndTheClientSaysSo()
    {
        var host = SmokeRun.Ready();

        await EnableDryRunAsync(host);

        var status = await host.GetJsonAsync("/api/bot/status");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(status.GetProperty("canToggleDryRun").GetBoolean(), Is.True);
            Assert.That(status.GetProperty("dryRun").GetBoolean(), Is.True);
        }
    }

    [Test]
    public async Task ABuyingPassOverDozensOfItemsDecidesForEveryOneAndSpendsNothing()
    {
        var host = SmokeRun.Ready();
        await EnableDryRunAsync(host);

        var created = await SeedBuyListFromInventoryAsync(host);
        if (created.Count == 0)
        {
            Assert.Ignore("No inventory to build a buy list from, so there is nothing to run a pass over.");
        }

        var before = await SpendingRowsAsync(host);
        using (await host.PostAsync("/api/bot/buying/start"))
        {
            await WaitForRowsAsync(host, PurchaseStatuses.DryRunBid, created.Count);
        }

        using var stopped = await host.PostAsync("/api/bot/buying/stop");

        var rows = await RowsAsync(host);
        var decided = Names(rows, PurchaseStatuses.DryRunBid);
        var spendingAfter = await SpendingRowsAsync(host);
        await TestContext.Out.WriteLineAsync($"dry-run bids: {decided.Count} of {created.Count} seeded");

        using (Assert.EnterMultipleScope())
        {
            // Every seeded item reached a decision. A pass that stops after the first is the failure this exists to catch,
            // and it is invisible with one item on the list.
            Assert.That(decided, Is.SupersetOf(created));
            // And nothing was actually bought or bid for real. This is the assertion that makes the stage safe to repeat.
            Assert.That(spendingAfter, Is.EqualTo(before));
        }
    }

    [Test]
    public async Task ASellingPassOverDozensOfItemsDecidesForEveryOneAndListsNothing()
    {
        var host = SmokeRun.Ready();
        await EnableDryRunAsync(host);

        var created = await SeedSellListFromInventoryAsync(host);
        if (created.Count == 0)
        {
            Assert.Ignore("No sellable inventory, so there is nothing to run a selling pass over.");
        }

        var listedBefore = await ListingCountAsync(host);
        using (await host.PostAsync("/api/bot/selling/start"))
        {
            await WaitForRowsAsync(host, PurchaseStatuses.SaleListed, created.Count);
        }

        using var stopped = await host.PostAsync("/api/bot/selling/stop");

        var decided = Names(await RowsAsync(host), PurchaseStatuses.SaleListed);
        var listedAfter = await ListingCountAsync(host);
        await TestContext.Out.WriteLineAsync($"dry-run listings: {decided.Count} of {created.Count} seeded");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decided, Is.SupersetOf(created));
            // Dry run logs a listing row with the same status a real one uses, so the row alone cannot prove nothing was
            // listed. The venue's own count is what can: it must not have moved.
            Assert.That(listedAfter, Is.EqualTo(listedBefore));
        }
    }

    // The pass has to keep up with the venue's rate limit rather than stall behind it. Not a benchmark: a three-minute
    // ceiling on dozens of items only fails if something waits on a per-item timeout or retries forever.
    [Test]
    public async Task ABuyingPassOverDozensOfItemsFinishesInsideTheWindow()
    {
        var host = SmokeRun.Ready();
        await EnableDryRunAsync(host);

        var created = await SeedBuyListFromInventoryAsync(host);
        if (created.Count == 0)
        {
            Assert.Ignore("No inventory to build a buy list from.");
        }

        var started = DateTimeOffset.UtcNow;
        using (await host.PostAsync("/api/bot/buying/start"))
        {
            var reached = await WaitForRowsAsync(host, PurchaseStatuses.DryRunBid, created.Count);
            using var stopped = await host.PostAsync("/api/bot/buying/stop");
            var elapsed = DateTimeOffset.UtcNow - started;
            await TestContext.Out.WriteLineAsync($"{created.Count} items decided in {elapsed.TotalSeconds:0}s");
            Assert.That(reached, Is.True, $"only some items were decided within {PassWindow.TotalMinutes:0} minutes");
        }
    }

    private static async Task EnableDryRunAsync(SmokeHost host)
    {
        using var response = await host.PostAsync("/api/bot/dry-run", new { enabled = true });
        Assert.That(response.IsSuccessStatusCode, Is.True, $"enabling dry run answered {(int)response.StatusCode}");
    }

    // Builds a buy list out of what the account holds, at a price taken from the venue's own recent trades. The price only
    // has to be plausible: dry run never places it, and asserting on it would make the stage depend on today's market.
    private static async Task<HashSet<string>> SeedBuyListFromInventoryAsync(SmokeHost host)
    {
        var created = new HashSet<string>(StringComparer.Ordinal);
        var inventory = await host.GetJsonAsync("/api/selling/inventory");

        foreach (var group in inventory.EnumerateArray())
        {
            if (created.Count >= Wanted)
            {
                break;
            }

            // Only Steam has a link format the buy list parses, and a buy item is created from a market link rather than a
            // name - a name alone is refused with 422. See BuyStageTests for the same constraint.
            if (!string.Equals(group.GetProperty("operator").GetString(), "Steam", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var hashName = group.GetProperty("marketHashName").GetString();
            if (string.IsNullOrEmpty(hashName) || !created.Add(hashName))
            {
                continue;
            }

            var response = await host.PostAsync("/api/buying", new
            {
                link = $"https://steamcommunity.com/market/listings/730/{Uri.EscapeDataString(hashName)}",
                name = hashName,
                basePrice = 1m,
                maxPrice = 1m,
                capped = true,
                undercut = false,
                priceStep = 0.01m,
                quantity = 1,
                snipeEnabled = false,
                snipePrice = (decimal?)null
            });

            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                created.Remove(hashName);
                await TestContext.Out.WriteLineAsync($"skipped {hashName}: {(int)response.StatusCode} {body}");
                continue;
            }

            // Tracked even in dry run: the buy item is a real config row on a real account, and an untracked one keeps
            // bidding once the run ends and dry run goes off.
            SmokeRun.Ledger.TrackBuyItem(JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid());
        }

        return created;
    }

    private static async Task<HashSet<string>> SeedSellListFromInventoryAsync(SmokeHost host)
    {
        var created = new HashSet<string>(StringComparer.Ordinal);
        var inventory = await host.GetJsonAsync("/api/selling/inventory");

        foreach (var group in inventory.EnumerateArray())
        {
            if (created.Count >= Wanted)
            {
                break;
            }

            if (group.GetProperty("count").GetInt32() <= 0)
            {
                continue;
            }

            var hashName = group.GetProperty("marketHashName").GetString();
            if (string.IsNullOrEmpty(hashName) || !created.Add(hashName))
            {
                continue;
            }

            var response = await host.PostAsync("/api/selling", new
            {
                @operator = group.GetProperty("operator").GetString(),
                @ref = group.TryGetProperty("ref", out var reference) ? reference.GetString() : null,
                name = hashName,
                marketHashName = hashName,
                phase = (string?)null,
                basePrice = 10_000m,
                minPrice = 9_999m,
                capped = true,
                undercut = false,
                priceStep = 0.01m,
                quantity = 1
            });

            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                created.Remove(hashName);
                await TestContext.Out.WriteLineAsync($"skipped {hashName}: {(int)response.StatusCode} {body}");
            }
        }

        return created;
    }

    private static async Task<JsonElement> RowsAsync(SmokeHost host) => await host.GetJsonAsync("/api/bot/purchases");

    private static HashSet<string> Names(JsonElement rows, string status)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows.EnumerateArray())
        {
            if (string.Equals(row.GetProperty("status").GetString(), status, StringComparison.Ordinal)
                && row.GetProperty("marketHashName").GetString() is { Length: > 0 } hashName)
            {
                names.Add(hashName);
            }
        }

        return names;
    }

    // Anything that means money moved or an order really rests on the book. Counted before and after so the stage can prove
    // a dry run stayed dry, rather than asserting it from the flag alone.
    private static async Task<int> SpendingRowsAsync(SmokeHost host)
    {
        var spending = new[] { PurchaseStatuses.Purchased, PurchaseStatuses.Sold, PurchaseStatuses.Bid };
        var rows = await RowsAsync(host);
        var count = 0;
        foreach (var row in rows.EnumerateArray())
        {
            if (spending.Contains(row.GetProperty("status").GetString(), StringComparer.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    private static async Task<int> ListingCountAsync(SmokeHost host)
    {
        var listings = await host.GetJsonAsync("/api/selling");
        return listings.ValueKind == JsonValueKind.Array ? listings.GetArrayLength() : 0;
    }

    // Polls rather than sleeping a fixed time: a pass over dozens of items behind a real rate limiter takes as long as the
    // venue makes it take, and a fixed wait is either flaky or slow.
    private static async Task<bool> WaitForRowsAsync(SmokeHost host, string status, int expected)
    {
        var deadline = DateTimeOffset.UtcNow + PassWindow;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (Names(await RowsAsync(host), status).Count >= expected)
            {
                return true;
            }

            await Task.Delay(TimeSpan.FromSeconds(3));
        }

        return false;
    }

    // The wire strings, which are what /api/bot/purchases actually returns. Kept here rather than referencing the domain
    // constants so a rename in the domain shows up as a failing smoke stage instead of silently matching nothing.
    private static class PurchaseStatuses
    {
        public const string DryRunBid = "dry_run_bid";
        public const string SaleListed = "sale_listed";
        public const string Purchased = "purchased";
        public const string Sold = "sold";
        public const string Bid = "bid";
    }
}