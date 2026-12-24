using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Bot;

public sealed record BotStatusResponse
{
    public required bool Buying { get; init; }

    public required bool Selling { get; init; }

    public DateTimeOffset? LastEventAt { get; init; }

    // Per venue and currency; the Buying and Selling cards each read their own half.
    public required IReadOnlyList<VenueTotalResponse> Today { get; init; }

    public required bool CanToggleDryRun { get; init; }

    public required bool DryRun { get; init; }

    public static BotStatusResponse From(BotStatusView view) => new()
    {
        Buying = view.Buying,
        Selling = view.Selling,
        LastEventAt = view.LastEventAt,
        Today = [.. view.Today.Select(VenueTotalResponse.From)],
        CanToggleDryRun = view.CanToggleDryRun,
        DryRun = view.DryRun,
    };
}

public sealed record VenueTotalResponse
{
    // The name, as every other response sends it - the raw enum arrives as a number and the venue's label resolves to
    // the literal key "operators.1.name".
    [OperatorName]
    public required string Operator { get; init; }

    // The code, as every other response sends it - Currency is a record, and serialized whole it arrives as an object
    // where the money formatter expects a string.
    public string? Currency { get; init; }

    public required int Purchases { get; init; }

    public required decimal Spent { get; init; }

    public required int Sales { get; init; }

    public required decimal Earned { get; init; }

    public static VenueTotalResponse From(VenueDailyTotal total) => new()
    {
        Operator = OperatorIds.Name(total.Operator),
        Currency = total.Currency?.Code,
        Purchases = total.Purchases,
        Spent = total.Spent,
        Sales = total.Sales,
        Earned = total.Earned,
    };
}