using SkinAuto.Client.Domain.Exceptions;
using System.Text.RegularExpressions;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

// TM encodes a doppler phase as a ?phase-product= query param and the hash name as the last path segment. Both are
// this venue's link shape, so reading them belongs to its adapter.
internal static partial class TmLink
{
    public static (string HashName, string? Phase) Parse(string? link)
    {
        if (!Uri.TryCreate(link?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainException(new DomainError("Enter a full market item link (https://…).", "link"));
        }

        var lastSegment = uri.Segments.LastOrDefault(s => s.Trim('/').Length > 0)?.Trim('/');
        var hashName = string.IsNullOrEmpty(lastSegment) ? null : Uri.UnescapeDataString(lastSegment);
        // The store's own pages end in a language or the item route - market.csgo.com/en/ read as an item named "en".
        if (string.IsNullOrWhiteSpace(hashName) || IsStorePage(hashName))
        {
            throw new DomainException(new DomainError("Could not read an item name from that link.", "link"));
        }

        return (hashName, PhaseFromQuery(uri.Query));
    }

    private static bool IsStorePage(string segment) =>
        segment.Equals("item", StringComparison.OrdinalIgnoreCase) || LanguageSegment().IsMatch(segment);

    [GeneratedRegex("^[a-z]{2}(-[a-z]{2,4})?$", RegexOptions.IgnoreCase)]
    private static partial Regex LanguageSegment();

    private static string? PhaseFromQuery(string query) =>
        query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Where(pair => pair.Length == 2 && pair[0] == "phase-product")
            .Select(pair => Uri.UnescapeDataString(pair[1]))
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
}