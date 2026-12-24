using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Bot.State;

public sealed record BotStatusView(
    bool Buying,
    bool Selling,
    DateTimeOffset? LastEventAt,
    IReadOnlyList<VenueDailyTotal> Today,
    bool CanToggleDryRun,
    bool DryRun);