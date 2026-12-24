using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators;

public sealed record ItemPresentation(string? Group, string? ImageUrl, string MarketUrl);

public sealed class ItemPresenter(IOperatorRegistry operators)
{
    // One width for every thumbnail on screen: the largest is 44px at 2x, and a single URL per row beats three.
    private const int ThumbnailWidth = 128;

    public ItemPresentation? For(OperatorId? venue, ItemRef item, string? listingId = null) =>
        venue is { } id && operators.All.FirstOrDefault(o => o.Id == id) is { } op
            ? new ItemPresentation(op.RefLabel(item.OperatorRef), op.ImageUrl(item, ThumbnailWidth)?.AbsoluteUri, op.ItemUrl(item, listingId).AbsoluteUri)
            : null;
}