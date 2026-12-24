using System.Collections.Concurrent;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Steam addresses a picture by the item's own icon hash, which only a description carries, so a thumbnail here can only
// come from a read that already happened - TM's CDN takes the hash name and needs no such thing. Global rather than
// per-profile: an icon hash is a public property of the item, like NameIdCache, and a copy per profile would be N copies
// of one string.
internal sealed class SteamIconCache
{
    private readonly ConcurrentDictionary<(int AppId, string MarketHashName), string> icons = new();

    public void Remember(int appId, string marketHashName, string iconPath) =>
        icons[(appId, marketHashName)] = iconPath;

    public string? Find(int appId, string marketHashName) =>
        icons.TryGetValue((appId, marketHashName), out var icon) ? icon : null;
}