namespace SkinAuto.Client.Infrastructure.Operators.Steam;

public sealed class SteamQueryRefusedException(string query, int result)
    : Exception($"Steam refused {query} (eResult {result.ToString(System.Globalization.CultureInfo.InvariantCulture)}).")
{
    public int Result { get; } = result;
}