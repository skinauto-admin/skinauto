using System.Text.Json;

namespace SkinAuto.Client.Smoke.Tests;

// What a buy stage is actually judged on. A venue answering 200 only proves it heard us; the item arriving proves the
// purchase. The inventory is read through the product's own endpoint, grouped per item, which is how the sell side sees it.
// Count is every copy, locked ones included, and Locked is the subset inside Steam's 7-day hold - so Count alone already
// notices a bought copy that arrives locked. Adding Locked on top counted each held copy twice, which is how one bought
// copy read as "10 to 12".
public sealed record InventoryCopies(string Venue, string MarketHashName, int Count, int Locked);

public static class SmokeInventory
{
    public static async Task<Dictionary<string, InventoryCopies>> SnapshotAsync(
        SmokeHost host, CancellationToken cancellationToken = default)
    {
        var inventory = await host.GetJsonAsync("/api/selling/inventory", cancellationToken);
        var copies = new Dictionary<string, InventoryCopies>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in inventory.EnumerateArray())
        {
            var venue = group.GetProperty("operator").GetString() ?? "";
            var name = group.GetProperty("marketHashName").GetString() ?? "";
            copies[Key(venue, name)] = new InventoryCopies(
                venue, name, group.GetProperty("count").GetInt32(), group.GetProperty("locked").GetInt32());
        }

        return copies;
    }

    // Polls until one more copy of the item exists than the snapshot held. Returns false on timeout rather than failing:
    // on market.com delivery is the seller's action, so a wait that runs out is inconclusive, not a defect in this product.
    public static async Task<bool> WaitForOneMoreCopyAsync(
        SmokeHost host,
        Dictionary<string, InventoryCopies> before,
        string venue,
        string marketHashName,
        TimeSpan within,
        CancellationToken cancellationToken = default)
    {
        var key = Key(venue, marketHashName);
        var had = before.TryGetValue(key, out var previous) ? previous.Count : 0;
        var deadline = DateTimeOffset.UtcNow + within;

        while (DateTimeOffset.UtcNow < deadline)
        {
            var now = await SnapshotAsync(host, cancellationToken);
            var has = now.TryGetValue(key, out var current) ? current.Count : 0;
            if (has > had)
            {
                await TestContext.Out.WriteLineAsync($"{venue} delivered {marketHashName}: {had} -> {has} copies");
                return true;
            }

            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
        }

        await TestContext.Out.WriteLineAsync(
            $"{venue} did not deliver {marketHashName} within {within.TotalMinutes:0} minute(s); still {had} copies");
        return false;
    }

    private static string Key(string venue, string marketHashName) => $"{venue}|{marketHashName}";
}