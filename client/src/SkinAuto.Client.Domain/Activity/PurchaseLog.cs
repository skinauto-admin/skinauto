using SkinAuto.Client.Domain.Operators;
using System.Linq.Expressions;

namespace SkinAuto.Client.Domain.Activity;

public sealed class PurchaseLog
{
    public static readonly Expression<Func<PurchaseLog, bool>> CountsAsPurchase =
        p => p.Status == PurchaseStatus.Purchased;

    // VenueFailing is verbose-only: the venue's own card already says it is unreachable, and a log row per outage is noise.
    public static bool IsMainActivity(string status) =>
        status is PurchaseStatus.Purchased or PurchaseStatus.Failed or PurchaseStatus.Unconfirmed or PurchaseStatus.Sold;

    // Money actually moved (a buy filled or an item sold), so the wallet balance changed.
    public static bool AffectsBalance(string status) => status is PurchaseStatus.Purchased or PurchaseStatus.Sold;

    public Guid Id { get; set; }

    // Null for the bot's own system rows (started, stopped, update available): those belong to no venue.
    public OperatorId? Operator { get; set; }

    public string? OperatorRef { get; set; }

    public required string MarketHashName { get; set; }

    public decimal Price { get; set; }

    // Stamped at write time rather than resolved from the venue's current currency when the row is rendered: a user who
    // switches their account currency would otherwise have every historical amount silently relabelled. Null on system
    // rows, which carry no money, and on rows written before this was recorded.
    public Currency? Currency { get; set; }

    public required string CustomId { get; set; }

    public required string Status { get; set; }

    public string? Stage { get; private set; }

    public int? Count { get; private set; }

    // The market item id when this log row records a filled buy order (won item); null for snipe buys. Dedupes fills.
    public long? MarketItemId { get; private set; }

    public DateTimeOffset Timestamp { get; set; }

    public void RecordStage(string? stage) => Stage = stage;

    public bool IsUnconfirmed => Status == PurchaseStatus.Unconfirmed;

    public void ConfirmPurchase(string? stage)
    {
        Status = PurchaseStatus.Purchased;
        Stage = stage;
    }

    public void FailUnconfirmed() => Status = PurchaseStatus.Failed;

    public static PurchaseLog Create(ItemKey item, decimal price, Currency currency, string customId, string status, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Operator = item.Operator,
        OperatorRef = item.OperatorRef,
        MarketHashName = item.MarketHashName,
        Price = price,
        Currency = currency,
        CustomId = customId,
        Status = status,
        Timestamp = now,
    };

    // Records an auto-bid order: a real order placed live, or an intended bid in dry-run.
    public static PurchaseLog CreateBid(ItemKey item, decimal price, Currency currency, DateTimeOffset now, bool dryRun) => new()
    {
        Id = Guid.NewGuid(),
        Operator = item.Operator,
        OperatorRef = item.OperatorRef,
        MarketHashName = item.MarketHashName,
        Price = price,
        Currency = currency,
        CustomId = $"bid-{Guid.NewGuid():N}",
        Status = dryRun ? PurchaseStatus.DryRunBid : PurchaseStatus.Bid,
        Timestamp = now,
    };

    public static PurchaseLog CreateFill(ItemKey item, decimal price, Currency currency, long marketItemId, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Operator = item.Operator,
        OperatorRef = item.OperatorRef,
        MarketHashName = item.MarketHashName,
        Price = price,
        Currency = currency,
        CustomId = $"order-{marketItemId}",
        Status = PurchaseStatus.Purchased,
        MarketItemId = marketItemId,
        Timestamp = now,
    };

    public static PurchaseLog CreateOrderRemoved(ItemKey item, decimal price, Currency currency, DateTimeOffset now) =>
        Create(item, price, currency, $"removed-{Guid.NewGuid():N}", PurchaseStatus.OrderRemoved, now);

    public static PurchaseLog CreateOrdersCleared(OperatorId @operator, int count, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Operator = @operator,
        MarketHashName = string.Empty,
        Price = 0m,
        Count = count,
        CustomId = $"cleared-{Guid.NewGuid():N}",
        Status = PurchaseStatus.OrdersCleared,
        Timestamp = now,
    };

    // Venue-scoped rather than a system row: the failure belongs to one market, and the log groups by operator. The reason
    // goes in Stage, which the log already renders as row detail - not in MarketHashName, where CreateSystem puts its
    // detail, because a venue-scoped row with something item-shaped in that field gets resolved as an item.
    public static PurchaseLog CreateVenueFailing(OperatorId @operator, string reason, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Operator = @operator,
        MarketHashName = string.Empty,
        Price = 0m,
        CustomId = $"venue-failing-{Guid.NewGuid():N}",
        Status = PurchaseStatus.VenueFailing,
        Stage = reason,
        Timestamp = now,
    };

    // Logged so the record does not end on "broken" once it has healed. One row each way, on the transition only.
    public static PurchaseLog CreateVenueRecovered(OperatorId @operator, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Operator = @operator,
        MarketHashName = string.Empty,
        Price = 0m,
        CustomId = $"venue-recovered-{Guid.NewGuid():N}",
        Status = PurchaseStatus.VenueRecovered,
        Timestamp = now,
    };

    // Venue-scoped for the same reason as CreateVenueFailing: presence is per market account, so a bare system row
    // leaves the user to guess which venue came online or dropped. Detail stays out of MarketHashName - a venue row with
    // something item-shaped there gets resolved as an item.
    public static PurchaseLog CreateVenuePresence(OperatorId @operator, string status, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Operator = @operator,
        MarketHashName = string.Empty,
        Price = 0m,
        CustomId = $"presence-{Guid.NewGuid():N}",
        Status = status,
        Timestamp = now,
    };

    public static PurchaseLog CreateSystem(string status, DateTimeOffset now, string detail = "") => new()
    {
        Id = Guid.NewGuid(),
        MarketHashName = detail,
        Price = 0m,
        CustomId = $"sys-{Guid.NewGuid():N}",
        Status = status,
        Timestamp = now,
    };

    public static PurchaseLog CreateSaleListed(ItemKey item, decimal price, Currency currency, DateTimeOffset now) =>
        Create(item, price, currency, $"list-{Guid.NewGuid():N}", PurchaseStatus.SaleListed, now);

    public static PurchaseLog CreateSaleRepriced(ItemKey item, decimal price, Currency currency, DateTimeOffset now) =>
        Create(item, price, currency, $"reprice-{Guid.NewGuid():N}", PurchaseStatus.SaleRepriced, now);

    public static PurchaseLog CreateSaleRemoved(ItemKey item, decimal price, Currency currency, DateTimeOffset now) =>
        Create(item, price, currency, $"unlist-{Guid.NewGuid():N}", PurchaseStatus.SaleRemoved, now);

    public static PurchaseLog CreateSold(ItemKey item, decimal price, Currency currency, long marketItemId, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Operator = item.Operator,
        OperatorRef = item.OperatorRef,
        MarketHashName = item.MarketHashName,
        Price = price,
        Currency = currency,
        CustomId = $"sold-{marketItemId}",
        Status = PurchaseStatus.Sold,
        MarketItemId = marketItemId,
        Timestamp = now,
    };

    public static PurchaseLog CreateSalesCleared(OperatorId @operator, int count, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Operator = @operator,
        MarketHashName = string.Empty,
        Price = 0m,
        Count = count,
        CustomId = $"sales-cleared-{Guid.NewGuid():N}",
        Status = PurchaseStatus.SalesCleared,
        Timestamp = now,
    };
}

public static class PurchaseStatus
{
    public const string DryRun = "dry_run";

    public const string DryRunBid = "dry_run_bid";

    public const string Bid = "bid";

    public const string Purchased = "purchased";

    public const string Failed = "failed";

    // The buy request died in flight, so the venue may or may not have filled it. Counted against the rule's quantity
    // until the reconciler asks the venue and settles it as Purchased or Failed.
    public const string Unconfirmed = "unconfirmed";

    public const string OrderRemoved = "order_removed";

    public const string OrdersCleared = "orders_cleared";

    public const string BuyingStarted = "buying_started";

    public const string BuyingStopped = "buying_stopped";

    public const string SellingStarted = "selling_started";

    public const string SellingStopped = "selling_stopped";

    public const string WentOnline = "went_online";

    public const string OnlineFailed = "online_failed";

    public const string UpdateAvailable = "update_available";

    public const string VenueFailing = "venue_failing";

    public const string VenueRecovered = "venue_recovered";

    public const string SaleListed = "sale_listed";

    public const string SaleRepriced = "sale_repriced";

    public const string Sold = "sold";

    public const string SaleRemoved = "sale_removed";

    public const string SalesCleared = "sales_cleared";
}