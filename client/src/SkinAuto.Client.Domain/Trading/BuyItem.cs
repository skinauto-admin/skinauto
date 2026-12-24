using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using System.Linq.Expressions;

namespace SkinAuto.Client.Domain.Trading;

public sealed class BuyItem
{
    public Guid Id { get; private set; }

    public OperatorId Operator { get; private set; }

    // Opaque routing data the owning operator stamped and is the only thing that reads it (TM stores its game).
    public string? OperatorRef { get; private set; }

    public string Name { get; private set; } = null!;

    public string MarketHashName { get; private set; } = null!;

    public string? Phase { get; private set; }

    public string? MarketLink { get; private set; }

    public Currency Currency { get; private set; } = null!;

    public decimal BasePrice { get; private set; }

    public decimal MaxPrice { get; private set; }

    public bool Capped { get; private set; }

    public bool Undercut { get; private set; }

    public decimal PriceStep { get; private set; }

    public int Quantity { get; private set; }

    public bool SnipeEnabled { get; private set; }

    public decimal SnipePrice { get; private set; }

    public bool Enabled { get; private set; }

    public DateTimeOffset ActiveSince { get; private set; }

    public static readonly Expression<Func<BuyItem, bool>> ActivePredicate = w => w.Enabled && w.Quantity > 0;

    private static readonly Func<BuyItem, bool> ActiveCheck = ActivePredicate.Compile();

    public bool IsActive => ActiveCheck(this);

    // What crosses an operator port: the item, its variant, and the sub-venue tag. No game, by design.
    public ItemRef ToRef() => new(MarketHashName, Phase, OperatorRef);

    // What the bot ledgers key on. Hash-level, because a venue addresses a resting order by hash and its cancel
    // call takes no variant.
    public ItemKey ToKey() => new(Operator, MarketHashName, OperatorRef);

    // Among watch items for the same market item only one drives the live order, oldest active first.
    // When it exhausts, the next-oldest takes over. Callers pre-filter by account currency.
    public static BuyItem? SelectActive(IEnumerable<BuyItem> sameItemGroup) =>
        sameItemGroup.Where(w => w.IsActive).OrderBy(w => w.ActiveSince).ThenBy(w => w.Id).FirstOrDefault();

    public bool IsSuppressed(Currency accountCurrency, bool isWinner) =>
        IsActive && MatchesCurrency(accountCurrency) && !isWinner;

    private BuyItem()
    {
    }

    public static BuyItem Create(
        OperatorRules rules,
        string? operatorRef,
        string? name,
        string marketHashName,
        string? phase,
        string? marketLink,
        Currency currency,
        decimal basePrice,
        decimal maxPrice,
        bool capped,
        bool undercut,
        decimal priceStep,
        int quantity,
        bool snipeEnabled,
        decimal? snipePrice)
    {
        if (string.IsNullOrWhiteSpace(marketHashName))
        {
            throw new DomainException(new DomainError("Market hash name must be provided.", nameof(marketHashName)));
        }

        var item = new BuyItem
        {
            Id = Guid.NewGuid(),
            Enabled = true,
            Operator = rules.Operator,
            OperatorRef = operatorRef,
            MarketHashName = marketHashName.Trim(),
            Phase = NormalizePhase(phase),
            MarketLink = string.IsNullOrWhiteSpace(marketLink) ? null : marketLink.Trim(),
            Currency = currency,
            ActiveSince = DateTimeOffset.UtcNow,
        };
        item.SetMutable(name, basePrice, maxPrice, capped, undercut, priceStep, quantity, snipeEnabled, snipePrice);
        return item;
    }

    public void Edit(
        string? name,
        Currency currency,
        decimal basePrice,
        decimal maxPrice,
        bool capped,
        bool undercut,
        decimal priceStep,
        int quantity,
        bool snipeEnabled,
        decimal? snipePrice,
        bool enabled)
    {
        SetMutable(name, basePrice, maxPrice, capped, undercut, priceStep, quantity, snipeEnabled, snipePrice);
        Currency = currency;
        if (enabled && !Enabled)
        {
            ActiveSince = DateTimeOffset.UtcNow;
        }

        Enabled = enabled;
    }

    public bool MatchesCurrency(Currency accountCurrency) => Currency == accountCurrency;

    public bool ShouldSnipeAt(decimal listingPrice) => IsActive && SnipeEnabled && listingPrice <= SnipePrice;

    public decimal? CeilingPrice => Capped ? MaxPrice : null;

    // The highest price we may bid: our max when capped, else the wallet balance (0 when unknown).
    public decimal EffectiveCeiling(decimal? walletBalance) => CeilingPrice ?? walletBalance ?? 0m;

    // bids is the full bid ladder (any order); walletBalance caps an uncapped item; currentOrderPrice is our live order,
    // or null when we have none. We only compete with the highest bid at or below our ceiling — a bid above it is out of
    // our league. Returns the price to place/re-order at, or None to leave our order unchanged.
    public BidInstruction DecideBid(IReadOnlyList<BookLevel> bids, decimal? walletBalance, decimal? currentOrderPrice, OperatorRules rules)
    {
        if (!IsActive)
        {
            return BidInstruction.None;
        }

        var ceiling = EffectiveCeiling(walletBalance);
        if (ceiling < BasePrice)
        {
            return BidInstruction.None;
        }

        var reachable = bids.Where(b => b.Price <= ceiling).OrderByDescending(b => b.Price).ToList();
        // The dearest *other* bidder, whether or not they outbid us. Being top already is exactly when there is room to
        // come down toward them, so "we are best, nothing to do" is the wrong answer here: it parked an order at base
        // with every rival far below, paying the whole spread away on every fill. Mirrors DecideAsk.
        var competitor = OrderBook.SelectRival(reachable, currentOrderPrice, Quantity);

        // Nobody left to price against, so base is the reference and we come back to it. Under undercut we may be
        // resting below base on purpose, and returning to it would hand back the discount we won - so only that holds.
        if (currentOrderPrice is { } held && competitor is null && Undercut && held < BasePrice)
        {
            return BidInstruction.None;
        }

        // Outbid the competitor one step above, clamped to the ceiling (even below base under undercut, to win cheaply).
        // At the ceiling we can't go higher, so we level with them there. No reachable competitor -> rest at base.
        var target = competitor is { } bid && (Undercut || bid >= BasePrice)
            ? Math.Min(bid + PriceStep, ceiling)
            : BasePrice;

        // Down to a price the venue can express, which for a bid is also the only safe direction: rounding up would pay
        // more than the ceiling allows. Below one tick there is no order to place.
        var priced = PriceTicks.Down(target, rules.PriceTick);
        if (priced <= 0)
        {
            return BidInstruction.None;
        }

        if (currentOrderPrice is { } current && Math.Abs(current - priced) < rules.PriceTick)
        {
            return BidInstruction.None;
        }

        return BidInstruction.Place(priced);
    }

    public bool OwnsFill(DateTimeOffset executedAt) => IsActive && executedAt > ActiveSince;

    // An item coming back from a backup or list file keeps the clock it had: a fill that landed just before the import still
    // counts against it, and the oldest of several rules for one item still leads.
    public void RestoreActiveSince(DateTimeOffset activeSince) => ActiveSince = activeSince;

    public void RecordFill() => Quantity = Math.Max(0, Quantity - 1);

    // A fill counted for a buy the venue turned out never to have made.
    public void ReturnFill() => Quantity++;

    private void SetMutable(string? name, decimal basePrice, decimal maxPrice, bool capped, bool undercut, decimal priceStep, int quantity, bool snipeEnabled, decimal? snipePrice)
    {
        if (basePrice <= 0)
        {
            throw new DomainException(new DomainError("Base price must be greater than zero.", nameof(basePrice)));
        }

        if (maxPrice < basePrice)
        {
            throw new DomainException(new DomainError("Max price must be at least the base price.", nameof(maxPrice)));
        }

        if (priceStep <= 0)
        {
            throw new DomainException(new DomainError("Price step must be greater than zero.", nameof(priceStep)));
        }

        if (quantity < 0)
        {
            throw new DomainException(new DomainError("Quantity cannot be negative.", nameof(quantity)));
        }

        var snipe = snipePrice ?? basePrice;
        if (snipeEnabled && (snipe <= 0 || snipe > maxPrice))
        {
            throw new DomainException(new DomainError("Snipe price must be between zero and the max price.", nameof(snipePrice)));
        }

        Name = string.IsNullOrWhiteSpace(name) ? MarketHashName : name.Trim();
        BasePrice = basePrice;
        MaxPrice = maxPrice;
        Capped = capped;
        Undercut = undercut;
        PriceStep = priceStep;
        Quantity = quantity;
        SnipeEnabled = snipeEnabled;
        SnipePrice = snipe;
    }

    private static string? NormalizePhase(string? phase) =>
        string.IsNullOrWhiteSpace(phase) ? null : phase.Trim().ToLowerInvariant();
}