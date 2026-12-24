using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal static partial class SteamEligibilityHandlerLog
{
    [LoggerMessage(
        EventId = 5511,
        Level = LogLevel.Debug,
        Message = "Passed Steam's market eligibility gate and replayed the request with {Cookies}")]
    public static partial void EligibilityGatePassed(this ILogger logger, string cookies);

    // The gate granting nothing is the case worth seeing: the account is not market-eligible, or Steam sent us somewhere
    // else entirely, and either way the request stays bounced rather than being retried forever.
    [LoggerMessage(
        EventId = 5512,
        Level = LogLevel.Warning,
        Message = "Steam's eligibility gate at {Gate} granted no cookie; leaving the request bounced")]
    public static partial void EligibilityGateGrantedNothing(this ILogger logger, string gate);

    [LoggerMessage(
        EventId = 5513,
        Level = LogLevel.Warning,
        Message = "Steam says this account may not use the market yet; allowed from {AllowedAt}")]
    public static partial void NotMarketEligible(this ILogger logger, string allowedAt);
}