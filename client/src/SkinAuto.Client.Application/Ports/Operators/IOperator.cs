using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports.Operators;

public interface IOperator
{
    OperatorId Id { get; }

    OperatorRules Rules { get; }

    bool Owns(Uri itemLink);

    // Throws DomainException for a link this operator owns but cannot read.
    ItemRef Parse(Uri itemLink);

    // True when this venue recognises the sub-venue tag. Nothing above the adapter may parse an OperatorRef, so the
    // owning operator is the only thing that can reject a bogus one before a rule is stored that could never trade.
    bool OwnsRef(string? operatorRef);

    // Display name for one of the venue's sub-markets; null when it has only one.
    string? RefLabel(string? operatorRef);

    // listingId deep-links one ask on the item's page, for a venue whose page can select one.
    Uri ItemUrl(ItemRef item, string? listingId = null);

    // The venue's own image CDN. Hosts and path shapes differ per venue, and the width a venue can actually serve is
    // its business, not the caller's. Null where the venue's CDN is keyed by something a hash name cannot supply -
    // Steam addresses pictures by icon hash, so it has none until it has read the item's description.
    Uri? ImageUrl(ItemRef item, int width);

    Task<OperatorReadiness> CheckReadinessAsync(CancellationToken cancellationToken = default);
}

// MessageKey is an i18n key, so the UI can render venue-specific setup steps without knowing the venue. Message is
// the same sentence in English: bot-start refuses with it today, because the API surfaces problem text verbatim and
// nothing translates a key yet. Detail is the venue's own words the sentence quotes, for the UI to put into its translation.
public sealed record ReadinessProblem(string MessageKey, string Message, string? DeepLink = null, string? Detail = null);

public sealed record OperatorReadiness(bool Configured, bool Enabled, IReadOnlyList<ReadinessProblem> Problems)
{
    public bool IsReady => Configured && Enabled && Problems.Count == 0;
}