namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// What the snipe path has to know about an item before it can address a single copy of it, and all of it immutable - so
// one request learns it and it is never re-read. The Steam Market probes expected this to be the canonical G… id alone; the description
// that carries the id carries the rest for free.
internal sealed class SteamItemFacts
{
    public int AppId { get; set; }

    public required string MarketHashName { get; set; }

    // market_bucket_group_id: the only key QueryListingsForItem accepts. Opaque, never parsed or reconstructed.
    public required string BucketGroupId { get; set; }

    // The item's own tags, as "Category=internal_name" pairs. The group spans every variant of a skin - all four wears
    // of AK-47 | Redline share one - so without these the cheapest listing in the group is a different item that merely
    // shares a name, and it is cheaper, which is exactly what a snipe would fall for.
    public required string Filters { get; set; }

    // Cases and keys are fungible and have no individually addressable listing, so there is nothing for a snipe to buy.
    public bool Commodity { get; set; }

    // Steam's economy CDN is keyed by this hash and nothing else - no item name can address a picture. It lives here
    // because it is immutable public data like the rest, and because the in-memory icon cache is empty after a restart,
    // which left every Steam watch row with no thumbnail until something happened to describe the item again.
    public string? IconUrl { get; set; }

    public IReadOnlyList<(string Category, string Tag)> TagFilters() =>
        [.. Filters.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .Select(parts => (parts[0], parts[1]))];

    public static string Encode(IEnumerable<(string Category, string Tag)> tags) =>
        string.Join(';', tags.Select(t => $"{t.Category}={t.Tag}"));
}