using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Shell.Endpoints;
using System.ComponentModel.DataAnnotations;

namespace SkinAuto.Client.Shell.Features.Operators;

// The overview row, shared by every venue because a list of cards has to be one shape. Anything a venue configures
// beyond this belongs to that venue's own endpoint, which is free to have a different shape entirely.
public sealed record OperatorResponse
{
    [OperatorName]
    public required string Id { get; init; }

    [OperatorStatusName]
    public required string Status { get; init; }

    public required bool Enabled { get; init; }

    public required int PollIntervalSeconds { get; init; }

    // What the interval actually works out to, which is what the card shows: a user who asks for 5 seconds across fifty
    // items is getting seventeen, and has to be able to see that.
    public required int EffectiveIntervalSeconds { get; init; }

    public required int WatchedItems { get; init; }

    // Owned on this venue but not listable yet, so the card can say so instead of looking like nothing is happening.
    public required int WaitingForLock { get; init; }

    public required bool LiveFeedEnabled { get; init; }

    public required bool SupportsLiveFeed { get; init; }

    // What the bot is doing with this venue right now, for every venue rather than only those that stream. Capability is
    // a separate question, which SupportsLiveFeed answers.
    [AllowedValues("idle", "starting", "working", "failing")]
    public required string Activity { get; init; }

    // Null until the venue's own balance has been read once, which is also what makes the card say "Detecting…".
    public string? Currency { get; init; }

    public decimal? Balance { get; init; }

    // The venue's own lowest acceptable price, so the dialog can hint with the right number instead of market.com's.
    public required decimal MinPrice { get; init; }

    public required decimal PriceTick { get; init; }

    public required IReadOnlyList<OperatorProblemResponse> Problems { get; init; }

    public static OperatorResponse From(OperatorView view) => new()
    {
        Id = view.Operator.ToString().ToLowerInvariant(),
        Status = StatusName(view.Status),
        Enabled = view.Enabled,
        PollIntervalSeconds = view.PollIntervalSeconds,
        EffectiveIntervalSeconds = view.EffectiveIntervalSeconds,
        WatchedItems = view.WatchedItems,
        WaitingForLock = view.WaitingForLock,
        LiveFeedEnabled = view.LiveFeedEnabled,
        SupportsLiveFeed = view.SupportsLiveFeed,
        Activity = view.Activity switch
        {
            VenueActivity.Starting => "starting",
            VenueActivity.Working => "working",
            VenueActivity.Failing => "failing",
            _ => "idle",
        },
        Currency = view.Currency,
        Balance = view.Balance,
        MinPrice = view.MinPrice,
        PriceTick = view.PriceTick,
        Problems = [.. view.Problems.Select(OperatorProblemResponse.From)],
    };

    public static string StatusName(OperatorStatus status) => status switch
    {
        OperatorStatus.NotSetUp => "not_set_up",
        OperatorStatus.NeedsAttention => "needs_attention",
        OperatorStatus.Paused => "paused",
        OperatorStatus.Checking => "checking",
        _ => "ready",
    };
}

public sealed record OperatorProblemResponse
{
    // An i18n key the frontend renders; Message is the same sentence in English for anything that cannot translate.
    public required string MessageKey { get; init; }

    public required string Message { get; init; }

    public string? DeepLink { get; init; }

    // The venue's own words for a refusal, quoted inside the translated sentence.
    public string? Detail { get; init; }

    public static OperatorProblemResponse From(ReadinessProblem problem) => new()
    {
        MessageKey = problem.MessageKey,
        Message = problem.Message,
        DeepLink = problem.DeepLink,
        Detail = problem.Detail,
    };
}