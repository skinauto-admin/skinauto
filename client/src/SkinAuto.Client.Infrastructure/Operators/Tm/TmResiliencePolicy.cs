using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal static class TmResiliencePolicy
{
    // buy/set-order/mass-* create or change real orders; a retry could duplicate them, so they're excluded.
    private static readonly string[] NonRetriableEndpoints =
        ["/buy", "/set-order", "/mass-add-to-sale", "/mass-set-price-mhn"];

    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(60);

    // The whole call, retries included. Replaces HttpClient's own 100 s timeout (switched off where the client is built),
    // which would otherwise cancel a slow call mid-retry.
    public static readonly TimeSpan TotalTimeout = TimeSpan.FromMinutes(3);

    public static void Configure(ResiliencePipelineBuilder<HttpResponseMessage> builder) =>
        builder
            .AddTimeout(TotalTimeout)
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldHandle = args => ValueTask.FromResult(
                    args.Outcome.Result is { } response
                    && ((int)response.StatusCode is >= 500 or 408)
                    && IsRetriableEndpoint(response.RequestMessage)),
            })
            .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                SamplingDuration = TimeSpan.FromSeconds(30),
                FailureRatio = 0.5,
                MinimumThroughput = 10,
                BreakDuration = TimeSpan.FromSeconds(15),
            })
            .AddTimeout(AttemptTimeout);

    private static bool IsRetriableEndpoint(HttpRequestMessage? request) =>
        request?.RequestUri is { } uri
        && !NonRetriableEndpoints.Any(e => uri.AbsolutePath.EndsWith(e, StringComparison.Ordinal));
}