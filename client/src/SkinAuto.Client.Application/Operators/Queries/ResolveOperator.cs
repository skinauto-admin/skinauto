using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators.Queries;

// Everything the buy/sell dialogs used to work out from the link themselves: which venue owns it, whether that venue is
// usable, what the item is called, and where its picture and page live. All four were hard-coded against TM's hosts.
public sealed record ResolvedItemView(
    OperatorId Operator,
    OperatorStatus Status,
    string MarketHashName,
    string? Variant,
    string? OperatorRef,
    string? Group,
    string? ImageUrl,
    string MarketUrl);

public sealed class ResolveOperatorHandler(IOperatorRegistry operators, GetOperatorHandler detail)
{
    private const int PreviewImageWidth = 128;

    // Null for a link no venue claims, which is a normal thing for a user to paste and not an error worth throwing.
    public async Task<ResolvedItemView?> HandleAsync(string link, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(link?.Trim(), UriKind.Absolute, out var uri) || operators.Resolve(uri) is not { } venue)
        {
            return null;
        }

        // Asked first, not as a fallback from a thrown Parse: a venue whose links name a group can only answer by querying
        // its market, and Parse - being synchronous - can do nothing but refuse. Parse still has the last word, and its
        // message names what it expected, so an unresolvable link explains itself through a 422.
        var item = (venue as IOperatorLinkResolver is { } resolver
            ? await resolver.ResolveLinkAsync(uri, cancellationToken)
            : null) ?? venue.Parse(uri);

        var view = await detail.HandleAsync(venue, cancellationToken);
        return new ResolvedItemView(
            venue.Id,
            view.Status,
            item.MarketHashName,
            item.Variant,
            item.OperatorRef,
            venue.RefLabel(item.OperatorRef),
            venue.ImageUrl(item, PreviewImageWidth)?.AbsoluteUri,
            venue.ItemUrl(item).AbsoluteUri);
    }
}