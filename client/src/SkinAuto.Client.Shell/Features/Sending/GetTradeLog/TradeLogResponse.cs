using SkinAuto.Client.Domain.Activity;
using System.ComponentModel.DataAnnotations;

namespace SkinAuto.Client.Shell.Features.Sending.GetTradeLog;

public sealed record TradeLogResponse(string TradeOfferId, [property: AllowedValues("trade", "market", "other")] string? Kind, string? Headline, string? Summary, string? Icon, string? Partner, string? Direction, string? Operator, string Status, [property: AllowedValues("auto", "manual")] string? Resolution, DateTimeOffset UpdatedAt)
{
    public static TradeLogResponse From(TradeLog log) =>
        new(log.TradeOfferId, log.Kind?.ToString().ToLowerInvariant(), log.Headline, log.Summary, log.Icon, log.Partner, log.Direction, log.Operator?.ToString(), log.Status, log.Resolution, log.UpdatedAt);
}