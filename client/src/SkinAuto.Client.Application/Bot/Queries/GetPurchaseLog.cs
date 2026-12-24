using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Queries;

public sealed record PurchaseLogView(Guid Id, OperatorId? Operator, string? OperatorRef, string MarketHashName, decimal Price, string? Currency, int? Count, string Status, string? Stage, DateTimeOffset Timestamp, ItemPresentation? Presentation);

public sealed class GetPurchaseLogHandler(IPurchaseLogStore purchases, ItemPresenter presenter)
{
    private const int RecentLimit = 50;

    public async Task<IReadOnlyList<PurchaseLogView>> HandleAsync(CancellationToken cancellationToken = default)
    {
        var logs = await purchases.ListRecentAsync(RecentLimit, cancellationToken);
        return [.. logs.Select(l => new PurchaseLogView(l.Id, l.Operator, l.OperatorRef, l.MarketHashName, l.Price, l.Currency?.Code, l.Count, l.Status, l.Stage, l.Timestamp,
            Presentation(l)))];
    }

    // Plenty of rows belong to a venue but to no item in particular - orders cleared, a market gone unreachable - and
    // ItemRef refuses to exist without a hash name. Building one regardless threw a domain error out of a GET, so a single
    // such row took the entire activity log down with a 422 rather than rendering without a thumbnail.
    private ItemPresentation? Presentation(PurchaseLog log) =>
        string.IsNullOrEmpty(log.MarketHashName)
            ? null
            : presenter.For(log.Operator, new ItemRef(log.MarketHashName, null, log.OperatorRef));
}