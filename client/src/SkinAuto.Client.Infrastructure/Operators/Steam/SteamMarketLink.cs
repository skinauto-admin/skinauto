using System.Globalization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// https://steamcommunity.com/market/listings/730/AK-47%20%7C%20Redline%20%28Field-Tested%29 - appid and hash name are
// the whole address, which is why Steam needs no id cache at all where TM needed name_id.
internal static class SteamMarketLink
{
    public static bool IsMarketHost(Uri link) =>
        link.Host.Equals("steamcommunity.com", StringComparison.OrdinalIgnoreCase)
        || link.Host.Equals("www.steamcommunity.com", StringComparison.OrdinalIgnoreCase);

    public static (int AppId, string MarketHashName)? TryParse(Uri link)
    {
        if (!IsMarketHost(link))
        {
            return null;
        }

        // AbsolutePath rather than Segments: the hash name arrives percent-encoded and this is what keeps it encoded
        // until we decode it ourselves. Steam's own ?filter= suffix is none of our business.
        var parts = link.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts is ["market", "listings", var app, var hash]
            && int.TryParse(app, CultureInfo.InvariantCulture, out var appId)
            && SteamApps.IsKnown(appId)
            && Uri.UnescapeDataString(hash) is { Length: > 0 } name
            && !IsBucketGroup(name)
            ? (appId, name)
            : null;
    }

    // Steam's grouped market page is addressed by market_bucket_group_id, a "G" followed by hex, and that group spans every
    // wear of a skin - market_name_inside_group is what separates them (measured 2026-09-19). So this is not a name we can
    // watch: it identifies four or five different items at four or five different prices, and picking one would be a guess
    // about which skin the user meant.
    public static bool IsBucketGroup(string marketHashName) =>
        marketHashName.Length > 1
        && marketHashName[0] == 'G'
        && marketHashName[1..].All(char.IsAsciiHexDigit);

    // The same test applied to a pasted URL, so the venue can claim the link and say what is wrong with it.
    public static bool IsGroupLink(Uri link) => TryParseGroup(link) is not null;

    // A grouped page as the user's clipboard holds it: the group id from the path, and Steam's own category_* filters from
    // the query string, which are what narrow the group to the wear they were looking at. appid is dropped - it repeats the
    // path - and anything else is left alone, because only Steam's filter names mean anything to its listings query.
    public static (int AppId, string BucketGroupId, Dictionary<string, string[]> Filters)? TryParseGroup(Uri link)
    {
        if (!IsMarketHost(link))
        {
            return null;
        }

        var parts = link.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts is not ["market", "listings", var app, var group]
            || !int.TryParse(app, CultureInfo.InvariantCulture, out var appId)
            || !SteamApps.IsKnown(appId)
            || Uri.UnescapeDataString(group) is not { Length: > 0 } groupId
            || !IsBucketGroup(groupId))
        {
            return null;
        }

        var filters = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var pair in link.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts2 = pair.Split('=', 2);
            if (parts2.Length == 2
                && parts2[0].StartsWith("category_", StringComparison.Ordinal)
                && parts2[0]["category_".Length..] is { Length: > 0 } category
                && Uri.UnescapeDataString(parts2[1]) is { Length: > 0 } tag)
            {
                filters[category] = [tag];
            }
        }

        return (appId, groupId, filters);
    }

    public static Uri ItemUrl(int appId, string marketHashName) =>
        new($"https://steamcommunity.com/market/listings/{appId}/{Uri.EscapeDataString(marketHashName)}");

    // Steam's economy CDN, whose path is the icon hash from the item's description and whose size suffix is "fit within
    // WxH" - so one width serves every thumbnail, as on TM.
    public static Uri ImageUrl(string iconPath, int width) =>
        new($"https://community.cloudflare.steamstatic.com/economy/image/{iconPath}/{width}fx{width}f");
}