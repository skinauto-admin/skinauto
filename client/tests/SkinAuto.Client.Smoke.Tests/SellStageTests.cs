using System.Net.Http.Json;
using System.Text.Json;

namespace SkinAuto.Client.Smoke.Tests;

// Stages 3, 5 and 7 of the live smoke plan: a real listing through the product's own auto-sell. On Steam it is listed one tick under
// the cheapest seller and the stage ends once the market shows it, which only happens after the authenticator answered its
// mobile confirmation; Steam completes any sale itself. On market.com it is sold into the best buy order and followed
// through: the product recording the sale and the handover trade being sent and confirmed. The per-venue price ceiling is
// what keeps "sell fast" from dumping a valuable item.
[Explicit("Trades on live venues with real money: run it deliberately, never as part of another test run.")]
[Category(SmokeCategory.Name)]
public class SellStageTests
{
    private static readonly TimeSpan ListingWindow = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan SaleWindow = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan HandoverWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(10);

    [TestCase("Tm")]
    [TestCase("Steam")]
    public async Task SellingAnOwnedItemAtTheLowestAskCompletes(string venue)
    {
        var host = SmokeRun.Ready();
        var configured = SmokeRun.Venue(await host.GetJsonAsync("/api/operators"), venue);
        var floor = configured.GetProperty("minPrice").GetDecimal();
        // The venue's own step, not one guessed from the currency: market.com prices USD in tenths of a cent, so a whole-cent
        // step listed a $0.027 item at $0.017 on 2026-10-02.
        var tick = configured.GetProperty("priceTick").GetDecimal();
        var ceiling = SmokeSettings.MaxItemPrice(venue);
        // Steam completes a sale on its own once the listing is live - no handover, no further confirmation - so the listing
        // reaching the market is the whole of our part. Waiting for a buyer there only measured Steam's queue.
        var steam = string.Equals(venue, "Steam", StringComparison.OrdinalIgnoreCase);
        SmokeSpend.RequireConfirmed();

        // Parked rules must not list: a previous stage may have left selling running, and a rule created while it runs is
        // listed at its parked price before it can be repriced - which put a Steam item up at 100 UAH for a pass.
        using var stopped = await host.PostAsync("/api/bot/selling/stop");

        var candidates = Sellable(await host.GetJsonAsync("/api/selling/inventory"), venue);
        if (candidates.Count == 0)
        {
            // Steam's 7-day hold means a freshly bought copy cannot be listed, so an account whose only copies are locked
            // skips here. That is a funding and timing situation, not a defect.
            Assert.Ignore($"{venue} has no unlocked copy to list.");
        }

        (Guid Id, string HashName, decimal Price)? chosen = null;
        var rejected = new List<string>();
        foreach (var candidate in candidates)
        {
            var hashName = candidate.GetProperty("marketHashName").GetString()!;
            var id = await ParkAsync(host, venue, candidate, hashName, Math.Ceiling(ceiling * 10m / tick) * tick, tick);
            var (lowestAsk, bestBid) = await BookAsync(host, id);

            // Steam is only listed, never waited on, so one tick under the book - or its floor - is enough.
            if (steam && lowestAsk is { } ask && ask <= ceiling)
            {
                chosen = (id, hashName, Math.Max(ask - tick, floor));
                break;
            }

            // market.com is sold into its best buy order, which takes the listing at once. One tick under the cheapest seller
            // was not enough: on 2026-10-02 208 other sellers matched a $0.025 listing within a pass and nobody bought.
            if (!steam && bestBid is { } bid && bid >= floor && bid <= ceiling)
            {
                chosen = (id, hashName, bid);
                break;
            }

            rejected.Add($"{hashName} (lowest ask {lowestAsk?.ToString() ?? "none"}, best bid {bestBid?.ToString() ?? "none"})");
            await SmokeRun.Ledger.RemoveSellItemAsync(id);
        }

        if (chosen is not { } sale)
        {
            Assert.Ignore($"No {venue} item has a usable price between the floor {floor} and the ceiling {ceiling}: {string.Join(", ", rejected)}.");
            return;
        }

        // Base and min both at the target pin the ask there: auto-sell can neither walk it down under a later undercutter
        // nor lift it back up, so the price that was authorised is the price that sells.
        using var priced = await host.Client.PutAsJsonAsync($"/api/selling/{sale.Id}", new
        {
            name = sale.HashName,
            basePrice = sale.Price,
            minPrice = sale.Price,
            capped = true,
            undercut = false,
            priceStep = tick,
            quantity = 1,
            enabled = true
        });
        Assert.That(priced.IsSuccessStatusCode, Is.True);

        var startedAt = DateTimeOffset.UtcNow;
        using var started = await host.PostAsync("/api/bot/selling/start");
        Assert.That(started.IsSuccessStatusCode, Is.True);

        // Listing is entirely our side - the rule, the pricer, and on Steam the authenticator answering the mobile
        // confirmation, without which the listing never becomes active. Not seeing it is a product failure, not a slow market.
        Assert.That(await ListedOrSoldAsync(host, venue, sale.Id, sale.HashName, startedAt), Is.True);
        if (steam)
        {
            return;
        }

        if (!await host.WaitForActivityAsync(venue, sale.HashName, "sold", startedAt, SaleWindow))
        {
            // A buyer is the one thing the product cannot supply. Teardown removes the listing.
            Assert.Ignore($"{venue} listed {sale.HashName} at {sale.Price} but nobody bought it within {SaleWindow.TotalMinutes:0} minutes.");
        }

        SmokeRun.Ledger.RecordSale($"{venue} {sale.HashName}", sale.Price);

        // market.com does not move the item itself: the seller has to send the trade, which is the handover that once never
        // happened at all, so it is asserted rather than assumed.
        Assert.That(await HandoverStatusAsync(host, venue, startedAt), Is.EqualTo("confirmed"));
    }

    // Created far above the ceiling while selling is stopped: the rule has to exist before the product will quote its live
    // book, and that quote is what the real price comes from.
    private static async Task<Guid> ParkAsync(SmokeHost host, string venue, JsonElement group, string hashName, decimal parked, decimal tick)
    {
        var created = await host.PostAsync("/api/selling", new
        {
            @operator = venue,
            @ref = group.GetProperty("ref").GetString(),
            marketHashName = hashName,
            phase = (string?)null,
            name = hashName,
            basePrice = parked,
            minPrice = parked,
            capped = true,
            undercut = false,
            priceStep = tick,
            quantity = 1
        });

        var body = await created.Content.ReadAsStringAsync();
        Assert.That(created.IsSuccessStatusCode, Is.True, $"POST /api/selling answered {(int)created.StatusCode}: {body}");

        var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
        SmokeRun.Ledger.TrackSellItem(id);
        return id;
    }

    // The sell list's own market view, keyed by rule id: both sides of the venue's live book for this item.
    private static async Task<(decimal? LowestAsk, decimal? BestBid)> BookAsync(SmokeHost host, Guid sellItemId)
    {
        var market = await host.GetJsonAsync("/api/selling/market");
        if (!market.TryGetProperty(sellItemId.ToString(), out var quote))
        {
            return (null, null);
        }

        return (Number(quote, "lowestAsk"), Number(quote, "bestBid"));
    }

    private static decimal? Number(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDecimal() : null;

    // The venue's own view rather than our local row: a local row proves we asked, not that the market accepted. On Steam an
    // unconfirmed listing is not active, so myAsk appears only after the confirmation is answered. A sale counts too: one
    // tick under the book can be bought between two polls, and on 2026-10-02 market.com did exactly that, so the listing was
    // never seen even though it had plainly happened.
    private static async Task<bool> ListedOrSoldAsync(SmokeHost host, string venue, Guid sellItemId, string hashName, DateTimeOffset since)
    {
        var deadline = DateTimeOffset.UtcNow + ListingWindow;
        while (DateTimeOffset.UtcNow < deadline)
        {
            var listings = await host.GetJsonAsync("/api/selling/market");
            if (listings.TryGetProperty(sellItemId.ToString(), out var mine)
                && mine.TryGetProperty("myAsk", out var myAsk)
                && myAsk.ValueKind == JsonValueKind.Number)
            {
                await TestContext.Out.WriteLineAsync($"{venue} reports our listing at {myAsk}");
                return true;
            }

            if (await host.WaitForActivityAsync(venue, hashName, "sold", since, TimeSpan.Zero))
            {
                return true;
            }

            await Task.Delay(Poll);
        }

        await TestContext.Out.WriteLineAsync($"last market payload for {venue}: {await host.GetJsonAsync("/api/selling/market")}");
        return false;
    }

    // The handover's trade-log row for this run: offer_created once the trade is sent, then confirmed once the authenticator
    // answers Steam's confirmation. Outgoing only, so the buy stage's incoming delivery cannot stand in for it. awaiting_confirm
    // is not an end state - the next confirmation poll can still answer it - so it is only what the assertion names on timeout.
    private static async Task<string?> HandoverStatusAsync(SmokeHost host, string venue, DateTimeOffset since)
    {
        string? last = null;
        var deadline = DateTimeOffset.UtcNow + HandoverWindow;
        while (DateTimeOffset.UtcNow < deadline)
        {
            foreach (var row in (await host.GetJsonAsync("/api/trade-log")).EnumerateArray())
            {
                if (string.Equals(row.GetProperty("operator").GetString(), venue, StringComparison.OrdinalIgnoreCase)
                    && row.GetProperty("direction").GetString() == "out"
                    && row.GetProperty("updatedAt").GetDateTimeOffset() >= since)
                {
                    last = row.GetProperty("status").GetString();
                    if (last is "confirmed" or "failed")
                    {
                        return last;
                    }
                }
            }

            await Task.Delay(Poll);
        }

        return last;
    }

    // Unlocked groups on this venue, the preferred item first, so a candidate stuck at the floor can give way to the next.
    private static List<JsonElement> Sellable(JsonElement inventory, string venue)
    {
        var preferred = SmokeSettings.PreferredItem();
        return [.. inventory.EnumerateArray()
            .Where(g => string.Equals(g.GetProperty("operator").GetString(), venue, StringComparison.OrdinalIgnoreCase)
                && g.GetProperty("count").GetInt32() - g.GetProperty("locked").GetInt32() > 0)
            .OrderByDescending(g => preferred is not null
                && (g.GetProperty("marketHashName").GetString() ?? "").StartsWith(preferred, StringComparison.OrdinalIgnoreCase))];
    }
}