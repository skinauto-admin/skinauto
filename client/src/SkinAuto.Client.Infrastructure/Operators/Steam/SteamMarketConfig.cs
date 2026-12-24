using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Steam's own settings row, in its own table like every other venue's. No live-feed column: Steam has nothing resembling
// a push feed, so the flag would read false forever.
internal sealed class SteamMarketConfig
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    // Detected from the Steam wallet, never chosen.
    public Currency? Currency { get; set; }

    public int PollIntervalSeconds { get; set; } = (int)SteamMarketBudget.DefaultPollInterval.TotalSeconds;

    // How far a price has to move before the adapter cancels and relists. Steam has no reprice primitive, and the relist
    // raises a fresh mobile confirmation - so this exists to stop the bot buzzing the user's phone over noise, not to save
    // the two requests. Steam's own, because no other venue has the problem: TM repriced in one call.
    public decimal RepriceHysteresisPercent { get; set; } = 2m;

    // When the user accepted the terms of trading here, and null until they have. Not part of OperatorConfig: every
    // other venue is an ordinary API a key buys access to, and only this one asks the user to accept a risk.
    public DateTimeOffset? ConsentAcceptedAt { get; set; }

    // No Enabled column: on this venue, being switched on *is* the acknowledgement. A second flag could disagree with the
    // consent beside it, and there is nothing sensible to show for "accepted, but off" - so trading here is allowed
    // exactly when the user has said they accept what it risks, and stops being allowed only if that is ever withdrawn.
    public OperatorConfig ToDomain() => OperatorConfig.Restore(
        OperatorId.Steam,
        ConsentAcceptedAt is not null,
        Currency,
        TimeSpan.FromSeconds(PollIntervalSeconds),
        liveFeedEnabled: false);

    // Enabled is deliberately not copied back: nothing but an acknowledgement may turn this venue on, which is also why
    // restoring a device backup does not - the new device asks for its own.
    public void CopyFrom(OperatorConfig config)
    {
        Currency = config.Currency;
        PollIntervalSeconds = (int)config.PollInterval.TotalSeconds;
    }
}