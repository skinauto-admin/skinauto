using Refit;
using System.Text.Json;
using System.Xml.Linq;

namespace SkinAuto.Client.Infrastructure.Steam;

internal sealed class SteamCommunityClient(HttpClient httpClient)
{
    private static readonly RefitSettings Settings =
        new(new SystemTextJsonContentSerializer(new JsonSerializerOptions(JsonSerializerDefaults.Web)));

    public ISteamApi Api { get; } = RestService.For<ISteamApi>(httpClient, Settings);

    // Public profile display name + avatar from the community XML profile: no Web API key, always current.
    public async Task<SteamProfileSummary> GetProfileAsync(ulong steamId, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await httpClient.GetStreamAsync($"/profiles/{steamId}?xml=1", cancellationToken);
            var root = (await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken)).Root;
            return new SteamProfileSummary(Clean(root?.Element("steamID")?.Value), Clean(root?.Element("avatarFull")?.Value));
        }
        catch
        {
            return new SteamProfileSummary(null, null);
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

internal sealed record SteamProfileSummary(string? Name, string? AvatarUrl);