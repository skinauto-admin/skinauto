using System.Net.Http.Json;
using System.Text.Json;

namespace SkinAuto.Client.Smoke.Tests;

// Stages 2 and 4 of the live smoke plan: the first stages that spend. Each places a real bid through the product's own auto-bid and is
// judged on the item arriving in inventory, not on a venue answering 200.
[Explicit("Trades on live venues with real money: run it deliberately, never as part of another test run.")]
[Category(SmokeCategory.Name)]
public class BuyStageTests
{
    private static readonly TimeSpan DeliveryWindow = TimeSpan.FromMinutes(6);

    // market.com gives a p2p seller 5 minutes to send the trade (measured 2026-10-03: send_until = purchase + 300s), then
    // cancels and refunds; our accept follows within a pass. Waiting longer only delays an inconclusive verdict.
    private static readonly TimeSpan TmDeliveryWindow = TimeSpan.FromMinutes(8);

    [TestCase("Tm")]
    [TestCase("Steam")]
    public async Task BuyingTheCheapestOwnedItemDeliversACopy(string venue)
    {
        var host = SmokeRun.Ready();
        var configured = SmokeRun.Venue(await host.GetJsonAsync("/api/operators"), venue);

        // An item the account already owns is known to exist and to trade on this venue. Picking from a live market search
        // instead would make the suite depend on whatever happens to be listed today.
        var isTm = string.Equals(venue, "Tm", StringComparison.OrdinalIgnoreCase);
        var named = isTm ? SmokeSettings.TmBuyItem() : null;
        var owned = named is null ? Owned(await host.GetJsonAsync("/api/selling/inventory"), venue) : null;
        if (named is null && owned is null)
        {
            Assert.Ignore($"{venue} has nothing in inventory to price a bid against.");
        }

        var hashName = named ?? owned!.Value.GetProperty("marketHashName").GetString()!;
        // Never below the venue's own floor: Steam refuses a buy order under three times its wallet minimum with a 200 and
        // success 8, a message that blames its servers rather than the price. minPrice already is that floor - measured
        // 2026-09-19 as 3 on a UAH wallet - so it is used as stated, not multiplied again.
        var floor = configured.TryGetProperty("minPrice", out var min) && min.ValueKind == JsonValueKind.Number
            ? min.GetDecimal()
            : 0m;
        if (floor <= 0m)
        {
            Assert.Ignore($"{venue} did not state a minimum price, so a bid cannot be floored to what it will accept.");
        }

        // A name alone is refused with 422: the buy list is built from market links, which is how a venue is identified and
        // how the item is resolved. Each link is the shape the product's own adapter parses.
        var link = isTm ? TmLink(owned, hashName) : SteamLink(venue, hashName);
        if (link is null)
        {
            Assert.Ignore($"No market link format is known for {venue}, so a buy item cannot be created.");
        }

        var before = await SmokeInventory.SnapshotAsync(host);
        SmokeSpend.RequireConfirmed();

        // Created at the floor, so it must not bid yet: the rule has to exist before the product will quote its live book,
        // and that quote is what the real price comes from. The previous case leaves buying running, and a rule created
        // under it is bid at once - before the ceiling and spend cap below have looked at the price.
        using var stopped = await host.PostAsync("/api/bot/buying/stop");
        var created = await host.PostAsync("/api/buying", new
        {
            link,
            name = hashName,
            basePrice = floor,
            maxPrice = floor,
            capped = true,
            undercut = false,
            // Must be positive even with undercutting off; the smallest step keeps it from moving the bid anywhere surprising.
            priceStep = 0.01m,
            quantity = 1,
            snipeEnabled = false,
            snipePrice = (decimal?)null
        });

        var body = await created.Content.ReadAsStringAsync();
        Assert.That(created.IsSuccessStatusCode, Is.True, $"POST /api/buying answered {(int)created.StatusCode}: {body}");

        // Tracked before anything else can fail: an untracked buy item keeps bidding after this run ends.
        var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
        SmokeRun.Ledger.TrackBuyItem(id);

        // The cheapest copy for sale right now, not the cheapest recent sale: a bid only fills when someone sells into it, so
        // a bid at a 3 UAH historical low sat unfilled under a 4 UAH book until the delivery window ran out.
        var price = Math.Max(await LowestAskAsync(host, venue, hashName, id), floor);
        SmokeSpend.Allow(venue, price, $"{venue} {hashName}");

        // market.com buys outright: a snipe takes the cheapest listing the moment a pass sees it at or under the price, which
        // is the venue's instant purchase rather than an order waiting for a seller. Its resting order stays at the floor so
        // the two cannot both fill. Steam has no instant purchase worth testing here, so it bids the ask instead.
        using var priced = await host.Client.PutAsJsonAsync($"/api/buying/{id}", new
        {
            name = hashName,
            basePrice = isTm ? floor : price,
            maxPrice = price,
            capped = true,
            undercut = false,
            priceStep = 0.01m,
            quantity = 1,
            snipeEnabled = isTm,
            snipePrice = isTm ? price : (decimal?)null,
            enabled = true
        });
        Assert.That(priced.IsSuccessStatusCode, Is.True);
        SmokeRun.Ledger.RecordSpend($"{venue} {hashName}", price);

        var startedAt = DateTimeOffset.UtcNow;
        using var started = await host.PostAsync("/api/bot/buying/start");
        Assert.That(started.IsSuccessStatusCode, Is.True);

        if (isTm)
        {
            await AssertTmPurchasedAsync(host, hashName, startedAt);

            // Judged on the product accepting the seller's offer, not on the inventory: a copy received in a trade arrives
            // Trade Protected, outside the inventory context the product reads, so counting copies never sees it.
            var received = await ReceiptStatusAsync(host, startedAt);
            if (received is null)
            {
                Assert.Ignore($"Tm bought {hashName} but no seller offer reached the product within {TmDeliveryWindow.TotalMinutes:0} minutes.");
            }

            Assert.That(received, Is.EqualTo("confirmed"));
            return;
        }

        var delivered = await SmokeInventory.WaitForOneMoreCopyAsync(host, before, venue, hashName, DeliveryWindow);
        if (!delivered)
        {
            // A Steam bid only fills when someone sells into it - silence that is not this product misbehaving, so the stage
            // is inconclusive rather than red, and the spend is recorded.
            Assert.Ignore($"{venue} accepted the bid but no copy arrived within {DeliveryWindow.TotalMinutes:0} minutes.");
        }

        // A pass that buys something has to say so: the product records the fill itself, which can trail the copy arriving
        // in inventory by a pass, hence the short wait.
        Assert.That(await host.WaitForActivityAsync(venue, hashName, "purchased", startedAt, TimeSpan.FromMinutes(1)), Is.True);
    }

    // The product's own incoming trade-log row for this run: confirmed once it accepted the seller's offer, failed when it
    // refused one. Null means no offer ever reached it - the seller let the window lapse.
    private static async Task<string?> ReceiptStatusAsync(SmokeHost host, DateTimeOffset since)
    {
        var deadline = DateTimeOffset.UtcNow + TmDeliveryWindow;
        while (DateTimeOffset.UtcNow < deadline)
        {
            foreach (var row in (await host.GetJsonAsync("/api/trade-log")).EnumerateArray())
            {
                if (string.Equals(row.GetProperty("operator").GetString(), "Tm", StringComparison.OrdinalIgnoreCase)
                    && row.GetProperty("direction").GetString() == "in"
                    && row.GetProperty("updatedAt").GetDateTimeOffset() >= since
                    && row.GetProperty("status").GetString() is "confirmed" or "failed")
                {
                    await TestContext.Out.WriteLineAsync($"Tm receipt: {row.GetProperty("status")} {row.GetProperty("summary")}");
                    return row.GetProperty("status").GetString();
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(10));
        }

        return null;
    }

    // The purchase is checked before delivery: the venue's own "bought" answer is what proves the product's buy call works,
    // and only the trade that follows depends on a seller. A refused buy fails; a listing someone else took first does not.
    private static async Task AssertTmPurchasedAsync(SmokeHost host, string hashName, DateTimeOffset since)
    {
        if (await host.WaitForActivityAsync("Tm", hashName, "purchased", since, TimeSpan.FromMinutes(3)))
        {
            return;
        }

        Assert.That(await host.WaitForActivityAsync("Tm", hashName, "failed", since, TimeSpan.Zero), Is.False);
        Assert.Ignore($"Tm bought no {hashName} within 3 minutes: the cheapest copy was likely taken before the snipe reached it.");
    }

    private static string? SteamLink(string venue, string hashName) =>
        string.Equals(venue, "Steam", StringComparison.OrdinalIgnoreCase)
            ? $"https://steamcommunity.com/market/listings/730/{Uri.EscapeDataString(hashName)}"
            : null;

    // The inventory row carries the product's own item page for it, on the host of the item's game - the same link the
    // adapter parses back, so the test never keeps a second copy of the venue's host map.
    // A named item has no row to read a page from; it is a CS2 name, so it gets CS2's item page.
    private static string? TmLink(JsonElement? owned, string hashName)
    {
        if (owned is not { } row)
        {
            return $"https://market.csgo.com/en/{Uri.EscapeDataString(hashName)}";
        }

        return row.TryGetProperty("marketUrl", out var url) ? url.GetString() : null;
    }

    private static JsonElement? Owned(JsonElement inventory, string venue)
    {
        var preferred = SmokeSettings.PreferredItem();
        JsonElement? fallback = null;
        foreach (var group in inventory.EnumerateArray())
        {
            if (string.Equals(group.GetProperty("operator").GetString(), venue, StringComparison.OrdinalIgnoreCase)
                && group.GetProperty("count").GetInt32() > 0)
            {
                var name = group.GetProperty("marketHashName").GetString() ?? "";
                if (preferred is not null && name.StartsWith(preferred, StringComparison.OrdinalIgnoreCase))
                {
                    return group;
                }

                fallback ??= group;
            }
        }

        return fallback;
    }

    // The buy list's own market view, keyed by rule id, whose price is the venue's best ask - the same number the Buying
    // screen shows beside the rule.
    private static async Task<decimal> LowestAskAsync(SmokeHost host, string venue, string hashName, Guid buyItemId)
    {
        var market = await host.GetJsonAsync("/api/buying/market");
        if (market.TryGetProperty(buyItemId.ToString(), out var quote)
            && quote.TryGetProperty("price", out var ask)
            && ask.ValueKind == JsonValueKind.Number)
        {
            return ask.GetDecimal();
        }

        Assert.Ignore($"{venue} quoted no copy of {hashName} for sale, so there is nothing a bid could fill against: {market}");
        return 0m;
    }
}