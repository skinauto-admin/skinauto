using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators.Queries;

// What the user has to do about a venue, in one word. Ordered by what they should act on first, which is also the order
// the resolver below checks: a venue with no credentials cannot have readiness problems worth reading.
public enum OperatorStatus
{
    NotSetUp,
    NeedsAttention,
    Paused,
    Ready,
    // The venue's first check is still out (a slow market). Not a problem to show - the card says so in its pill only.
    Checking,
}

public sealed record OperatorView(
    OperatorId Operator,
    OperatorStatus Status,
    bool Enabled,
    int PollIntervalSeconds,
    // What the interval works out to in practice. A floor on how close together this venue's requests may go means a
    // watch list cannot be refreshed faster than items x requests-per-quote x spacing, whatever the user asked for - so
    // the card has to show this rather than the number they typed.
    int EffectiveIntervalSeconds,
    int WatchedItems,
    // Copies owned on this venue that cannot be listed yet, so the state is readable without opening Selling. Read off
    // the sync the sell loop already keeps, never fetched: a card poll must not cost an inventory call.
    int WaitingForLock,
    bool LiveFeedEnabled,
    bool SupportsLiveFeed,
    VenueActivity Activity,
    string? Currency,
    decimal? Balance,
    // The lowest price this venue will accept, taken from its own rules - Steam derives it from the wallet, so it is 3.00 on
    // a hryvnia account and 0.03 on a dollar one. On screen as a hint, because the number is the venue's and not ours.
    decimal MinPrice,
    // The smallest step a price may move by: whole hryvnia on a UAH Steam wallet, a tenth of a cent on market.com - so
    // "one step under" cannot be guessed from the currency alone.
    decimal PriceTick,
    IReadOnlyList<ReadinessProblem> Problems);

public sealed class GetOperatorHandler(
    IOperatorRegistry operators,
    OperatorConfigs configs,
    IBotState botState,
    IBuyItemStore buyItems,
    ISellItemStore sellItems,
    InventorySync inventory,
    OperatorStatusCache statuses)
{
    public Task<OperatorView> HandleAsync(OperatorId id, CancellationToken cancellationToken = default) =>
        HandleAsync(operators.Get(id), cancellationToken);

    public async Task<OperatorView> HandleAsync(IOperator venue, CancellationToken cancellationToken = default)
    {
        // Null until the venue's first check finishes, so a market that does not answer delays the card's status, not the page.
        var snapshot = await statuses.GetAsync(venue.Id, cancellationToken);

        // Read after the check: fetching the balance is what detects the currency, so reading config first left the first
        // ever look at the page saying "Detecting…" about a currency it already has.
        var config = await configs.ForAsync(venue, cancellationToken);
        var status = snapshot is null ? OperatorStatus.Checking : Status(snapshot.Readiness, config.Enabled);
        var balance = status == OperatorStatus.Ready ? snapshot!.Balance : null;
        var watched = await WatchedAsync(venue.Id, cancellationToken);

        return new OperatorView(
            venue.Id,
            status,
            config.Enabled,
            (int)config.PollInterval.TotalSeconds,
            EffectiveIntervalSeconds(config.PollInterval, venue.Rules.RequestSpacing, watched * venue.Rules.RequestsPerQuote),
            watched,
            inventory.Cached(venue.Id).Count(i => i.Locked),
            config.LiveFeedEnabled,
            venue is IOperatorFeed,
            botState.ActivityFor(venue.Id),
            config.Currency?.Code,
            balance,
            venue.Rules.MinListingPrice,
            venue.Rules.PriceTick,
            snapshot?.Readiness.Problems ?? []);
    }

    // Both sweeps quote one book per item, so an item watched for buying and for selling is two requests a cycle.
    private async Task<int> WatchedAsync(OperatorId venue, CancellationToken cancellationToken)
    {
        var bids = (await buyItems.ListEnabledAsync(cancellationToken))
            .Select(w => w.ToKey()).Where(k => k.Operator == venue).Distinct().Count();
        var sells = (await sellItems.ListEnabledAsync(cancellationToken)).Count(s => s.ToKey().Operator == venue);
        return bids + sells;
    }

    private static int EffectiveIntervalSeconds(TimeSpan configured, TimeSpan spacing, int watched) =>
        (int)Math.Ceiling(Math.Max(configured.TotalSeconds, (spacing * watched).TotalSeconds));

    private static OperatorStatus Status(OperatorReadiness readiness, bool enabled) => readiness switch
    {
        { Configured: false } => OperatorStatus.NotSetUp,
        { Problems.Count: > 0 } => OperatorStatus.NeedsAttention,
        _ when !enabled => OperatorStatus.Paused,
        _ => OperatorStatus.Ready,
    };
}