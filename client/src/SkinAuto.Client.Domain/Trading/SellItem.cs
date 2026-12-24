using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using System.Linq.Expressions;

namespace SkinAuto.Client.Domain.Trading;

public sealed class SellItem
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

    public decimal MinPrice { get; private set; }

    public bool Capped { get; private set; }

    public bool Undercut { get; private set; }

    public decimal PriceStep { get; private set; }

    public int Quantity { get; private set; }

    public bool Enabled { get; private set; }

    public DateTimeOffset ListedSince { get; private set; }

    public static readonly Expression<Func<SellItem, bool>> ActivePredicate = s => s.Enabled && s.Quantity > 0;

    private static readonly Func<SellItem, bool> ActiveCheck = ActivePredicate.Compile();

    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    public bool IsActive => ActiveCheck(this);

    // What crosses an operator port: the item, its variant, and the sub-venue tag. No game, by design.
    public ItemRef ToRef() => new(MarketHashName, Phase, OperatorRef);

    // What the bot ledgers key on. Hash-level, because a venue addresses a listing by hash and its removal call
    // takes no variant.
    public ItemKey ToKey() => new(Operator, MarketHashName, OperatorRef);

    private SellItem()
    {
    }

    public static SellItem Create(
        OperatorRules rules,
        string? operatorRef,
        string? name,
        string marketHashName,
        string? phase,
        string? marketLink,
        Currency currency,
        decimal basePrice,
        decimal minPrice,
        bool capped,
        bool undercut,
        decimal priceStep,
        int quantity)
    {
        if (string.IsNullOrWhiteSpace(marketHashName))
        {
            throw new DomainException(new DomainError("Market hash name must be provided.", nameof(marketHashName)));
        }

        var item = new SellItem
        {
            Id = Guid.NewGuid(),
            Enabled = true,
            Operator = rules.Operator,
            OperatorRef = operatorRef,
            MarketHashName = marketHashName.Trim(),
            Phase = NormalizePhase(phase),
            MarketLink = string.IsNullOrWhiteSpace(marketLink) ? null : marketLink.Trim(),
            Currency = currency,
            ListedSince = DateTimeOffset.UtcNow,
        };
        item.SetMutable(rules, name, basePrice, minPrice, capped, undercut, priceStep, quantity);
        return item;
    }

    public void Edit(
        OperatorRules rules,
        string? name,
        Currency currency,
        decimal basePrice,
        decimal minPrice,
        bool capped,
        bool undercut,
        decimal priceStep,
        int quantity,
        bool enabled)
    {
        SetMutable(rules, name, basePrice, minPrice, capped, undercut, priceStep, quantity);
        Currency = currency;
        if (enabled && !Enabled)
        {
            ListedSince = DateTimeOffset.UtcNow;
        }

        Enabled = enabled;
    }

    public bool MatchesCurrency(Currency accountCurrency) => Currency == accountCurrency;

    public decimal? FloorPrice => Capped ? MinPrice : null;

    // The lowest price our config and the venue allow: our own min when capped, never below the venue's hard minimum
    // (which the venue rejects outright). The best bid is deliberately not a factor - the user's min and base are the
    // bounds they set and see, and letting a buy order push the ask outside [min, base] is the surprise this removed.
    public decimal EffectiveFloor(OperatorRules rules) =>
        Math.Max(FloorPrice ?? rules.MinListingPrice, rules.MinListingPrice);

    // The cheapest *other* seller we would price against, or null when the ladder holds nobody but us. Exposed because
    // it is the one input to the verdict that cannot be read back off the ladder: whether the entry at our own price is
    // ours or a rival's is a judgement, and a held ask is indistinguishable from a contested one without it.
    public decimal? RivalAsk(IReadOnlyList<BookLevel> asks, OperatorRules rules, decimal? currentAskPrice, int listedCount)
    {
        var floor = EffectiveFloor(rules);
        // Being cheapest already is exactly when there is room to move up toward them, so the buy side's "we are best,
        // nothing to do" is the wrong answer here: it parked a listing at the floor with every rival far above it,
        // giving away the whole spread.
        return OrderBook.SelectRival([.. asks.Where(a => a.Price >= floor).OrderBy(a => a.Price)], currentAskPrice, listedCount);
    }

    // Inverse of BuyItem.DecideBid. asks is the full ask ladder (any order); currentAskPrice is our live listing,
    // or null when we're not listed yet. listedCount is how many copies we currently have on sale (to tell our own
    // listing from a genuine tie). We only compete with the cheapest ask at or above our floor - a seller below it is
    // out of our league. Base bounds the ask at [floor, base] unless Undercut, which lets a pricier competitor pull it
    // above base (nothing else can: with no competitor we still rest at base).
    public AskInstruction DecideAsk(IReadOnlyList<BookLevel> asks, OperatorRules rules, decimal? currentAskPrice, int listedCount = 0)
    {
        if (!IsActive)
        {
            return AskInstruction.None;
        }

        var floor = EffectiveFloor(rules);
        var ceiling = Math.Max(BasePrice, floor);
        var competitor = RivalAsk(asks, rules, currentAskPrice, listedCount);

        // Nobody left to price against, so base is the reference and we climb back to it. Under undercut we may be resting
        // above base on purpose, and returning to it would hand back the spread we climbed for - so only that case holds.
        if (currentAskPrice is { } held && competitor is null && Undercut && held > ceiling)
        {
            return AskInstruction.None;
        }

        // One step under the cheapest rival, never below the floor - at the floor we can't go lower, so we sit level with
        // them ("on the same level"). Undercut's only job is to lift the ceiling: without it base caps the ask, so a rival
        // above base leaves us resting at base; with it we take the step below them and earn the difference.
        var target = competitor is { } ask && (Undercut || ask <= ceiling)
            ? Math.Max(ask - PriceStep, floor)
            : ceiling;

        // Rounded to a price the venue can express before anything is compared to it: on a whole-unit wallet an
        // unrounded ask is refused outright, and comparing against the unrounded one would re-decide the same move every
        // cycle. A tick too coarse to fit between floor and ceiling leaves nothing listable.
        if (PriceTicks.Between(target, floor, Math.Max(ceiling, target), rules.PriceTick) is not { } priced)
        {
            return AskInstruction.None;
        }

        if (currentAskPrice is { } current && Math.Abs(current - priced) < rules.PriceTick)
        {
            return AskInstruction.None;
        }

        return AskInstruction.Place(priced);
    }

    // How many more copies to put up for sale: the shortfall from the target Quantity, bounded by the unlisted copies
    // we actually own.
    public int CopiesToList(int currentlyListed, int availableToList) =>
        Math.Max(0, Math.Min(Quantity - currentlyListed, availableToList));

    // A venue's sale time comes from its clock and ListedSince from this PC's, so a PC running fast would disown a real
    // sale made in its first minutes, every pass. The slack only risks a sale made in the minutes before listing.
    public bool OwnsSale(DateTimeOffset soldAt) => IsActive && soldAt > ListedSince - ClockSkew;

    // As BuyItem.RestoreActiveSince: a sale just before an import still counts against the item it came back as.
    public void RestoreListedSince(DateTimeOffset listedSince) => ListedSince = listedSince;

    public void RecordSale() => Quantity = Math.Max(0, Quantity - 1);

    private void SetMutable(OperatorRules rules, string? name, decimal basePrice, decimal minPrice, bool capped, bool undercut, decimal priceStep, int quantity)
    {
        if (basePrice < rules.MinListingPrice)
        {
            throw new DomainException(new DomainError($"Base price cannot be below this market's minimum of {rules.MinListingPrice}.", nameof(basePrice)));
        }

        if (minPrice < rules.MinListingPrice || minPrice > basePrice)
        {
            throw new DomainException(new DomainError($"Min price must be between this market's minimum of {rules.MinListingPrice} and the base price.", nameof(minPrice)));
        }

        if (priceStep <= 0)
        {
            throw new DomainException(new DomainError("Price step must be greater than zero.", nameof(priceStep)));
        }

        if (quantity < 0)
        {
            throw new DomainException(new DomainError("Quantity cannot be negative.", nameof(quantity)));
        }

        Name = string.IsNullOrWhiteSpace(name) ? MarketHashName : name.Trim();
        BasePrice = basePrice;
        MinPrice = minPrice;
        Capped = capped;
        Undercut = undercut;
        PriceStep = priceStep;
        Quantity = quantity;
    }

    private static string? NormalizePhase(string? phase) =>
        string.IsNullOrWhiteSpace(phase) ? null : phase.Trim().ToLowerInvariant();
}