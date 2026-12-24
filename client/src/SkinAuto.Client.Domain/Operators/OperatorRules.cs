namespace SkinAuto.Client.Domain.Operators;

// Fees are deliberately absent: adapters convert prices to net-to-the-user at the port boundary, so the pricing
// rules never see one. What remains here is the residue that cannot be normalised away.
public sealed record OperatorRules(
    OperatorId Operator,
    decimal MinListingPrice,
    decimal PriceTick,
    bool SupportsBuyOrders,
    bool SupportsSnipe,
    // Seeds OperatorConfig.PollInterval: rate budgets differ by more than an order of magnitude between venues.
    TimeSpan DefaultPollInterval,
    // The closest together this venue's requests may be sent. One quote per item means a watch list cannot be refreshed
    // faster than items x this, however short an interval the user asks for - so it is what makes the honest cycle time
    // computable instead of a number only the adapter knows.
    TimeSpan RequestSpacing,
    // Requests one quote actually costs. TM has no endpoint carrying both sides of the book, so its bid ladder and its
    // ask ladder are two reads - and the spacing limiter is shared, so a watch list takes twice as long to come round
    // as items x spacing suggests. The card has to say the real number.
    int RequestsPerQuote = 1,
    // Seeds OperatorConfig.Enabled. False for a venue a user has to opt into rather than merely configure - Steam
    // trading is undocumented web access and carries account-level risk, so it may not arrive switched on.
    bool EnabledByDefault = true);