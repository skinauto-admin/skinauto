using SkinAuto.Client.Domain;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

// market.csgo's own settings row. Its own table, not a shared one: what a user configures is exactly what differs
// between venues, and a column Steam needs has no business appearing here reading null forever.
internal sealed class TmConfig
{
    // Single row per account: TM serves one account across its four game domains.
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public bool Enabled { get; set; } = true;

    // Detected from TM's own balance, never chosen.
    public Currency? Currency { get; set; }

    public int PollIntervalSeconds { get; set; }

    public bool LiveFeedEnabled { get; set; } = true;

    public OperatorConfig ToDomain() => OperatorConfig.Restore(
        OperatorId.Tm, Enabled, Currency, TimeSpan.FromSeconds(PollIntervalSeconds), LiveFeedEnabled);

    public void CopyFrom(OperatorConfig config)
    {
        Enabled = config.Enabled;
        Currency = config.Currency;
        PollIntervalSeconds = (int)config.PollInterval.TotalSeconds;
        LiveFeedEnabled = config.LiveFeedEnabled;
    }
}