using SkinAuto.Client.Domain.Exceptions;
using System.Globalization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Steam serves every game's market from one host and tells them apart by appid, so the appid *is* the sub-venue tag the
// operator stamps on ItemRef.OperatorRef. The set is the four games this product already covers, not all of Steam.
internal static class SteamApps
{
    // The tradable-inventory context for all four. Steam's other contexts hold gifts and coupons, which never trade.
    public const int Context = 2;

    private static readonly Dictionary<int, string> Labels = new()
    {
        [730] = "CS2",
        [570] = "Dota 2",
        [252490] = "Rust",
        [440] = "Team Fortress 2",
    };

    public static IReadOnlyCollection<int> All => Labels.Keys;

    public static bool IsKnown(int appId) => Labels.ContainsKey(appId);

    public static string Ref(int appId) => appId.ToString(CultureInfo.InvariantCulture);

    public static string? Label(string? operatorRef) => TryParse(operatorRef, out var appId) ? Labels[appId] : null;

    public static bool TryParse(string? operatorRef, out int appId) =>
        int.TryParse(operatorRef, CultureInfo.InvariantCulture, out appId) && IsKnown(appId);

    public static int Require(string? operatorRef) =>
        TryParse(operatorRef, out var appId)
            ? appId
            : throw new DomainException(new DomainError($"Steam item is missing its app reference ('{operatorRef}')."));
}