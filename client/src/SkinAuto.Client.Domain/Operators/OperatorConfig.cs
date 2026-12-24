using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Domain.Operators;

// What the user configures about a venue, as against what the venue imposes on them (OperatorRules). Owner-scoped: a
// detected currency belongs to one account's wallet, so it was only ever global by accident of there being one venue.
public sealed class OperatorConfig
{
    public OperatorId Operator { get; private set; }

    public bool Enabled { get; private set; } = true;

    // Detected from the venue's own balance, never chosen, and null until the first successful read.
    public Currency? Currency { get; private set; }

    public TimeSpan PollInterval { get; private set; }

    public bool LiveFeedEnabled { get; private set; } = true;

    // Nothing trades on a venue whose currency we have not read: every stored price would be denominated in a guess.
    public bool IsTradable => Enabled && Currency is not null;

    private OperatorConfig()
    {
    }

    public static OperatorConfig ForVenue(OperatorRules rules) =>
        new() { Operator = rules.Operator, Enabled = rules.EnabledByDefault, PollInterval = rules.DefaultPollInterval };

    // Rehydration from whatever table the owning venue keeps its row in. Each venue's table is its own, so no shape is
    // shared and no venue inherits a column that means nothing to it; these five fields are what the engine reads.
    public static OperatorConfig Restore(
        OperatorId venue, bool enabled, Currency? currency, TimeSpan pollInterval, bool liveFeedEnabled) =>
        new()
        {
            Operator = venue,
            Enabled = enabled,
            Currency = currency,
            PollInterval = pollInterval,
            LiveFeedEnabled = liveFeedEnabled,
        };

    public void Enable() => Enabled = true;

    public void Disable() => Enabled = false;

    public void EnableLiveFeed() => LiveFeedEnabled = true;

    public void DisableLiveFeed() => LiveFeedEnabled = false;

    public void DetectCurrency(Currency currency) => Currency = currency;

    public void PollEvery(TimeSpan interval)
    {
        if (interval < TimeSpan.FromSeconds(1))
        {
            throw new DomainException(new DomainError("Polling interval must be at least 1 second.", nameof(interval)));
        }

        PollInterval = interval;
    }
}