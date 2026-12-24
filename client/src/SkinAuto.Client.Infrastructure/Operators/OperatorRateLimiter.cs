using System.Collections.Concurrent;
using System.Net;

namespace SkinAuto.Client.Infrastructure.Operators;

// Hands out evenly-spaced slots so a burst across several calls cannot trip the budget, and absorbs a 429 by pushing the
// next slot out rather than by failing the call.
internal sealed class OperatorRateLimiter(TimeSpan minInterval, TimeProvider time)
{
    // What to wait when the venue throttles us without saying for how long. Nothing measured it: the venues that do
    // answer 429 send Retry-After, and this is the conservative guess for the ones that do not.
    private static readonly TimeSpan BlindCooldown = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();
    private DateTimeOffset _nextSlot = DateTimeOffset.MinValue;

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset slot;
        lock (_gate)
        {
            var now = time.GetUtcNow();
            slot = _nextSlot > now ? _nextSlot : now;
            _nextSlot = slot + minInterval;
        }

        var wait = slot - time.GetUtcNow();
        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, time, cancellationToken);
        }
    }

    public void BackOff(TimeSpan? retryAfter)
    {
        var until = time.GetUtcNow() + (retryAfter ?? BlindCooldown);
        lock (_gate)
        {
            _nextSlot = _nextSlot > until ? _nextSlot : until;
        }
    }
}

// One limiter per endpoint class, because a budget is not always per venue: the Steam Market probes watched Steam's inventory page answer
// 429 while /market/orderbook kept returning 200 in the same minute. A single gate would make that cooldown everyone's,
// so a venue that only has one budget classifies everything the same and gets exactly what it had.
internal sealed class OperatorRateLimiters(TimeSpan minInterval, Func<Uri, string>? classify = null, TimeProvider? time = null)
{
    public TimeProvider Time { get; } = time ?? TimeProvider.System;

    private readonly ConcurrentDictionary<string, OperatorRateLimiter> _byClass = new(StringComparer.Ordinal);

    public OperatorRateLimiter For(Uri url) =>
        _byClass.GetOrAdd(classify?.Invoke(url) ?? string.Empty, _ => new OperatorRateLimiter(minInterval, Time));
}

internal sealed class RateLimitingHandler(OperatorRateLimiters limiters) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var limiter = limiters.For(request.RequestUri!);
        await limiter.WaitAsync(cancellationToken);

        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            limiter.BackOff(RetryAfter(response, limiters.Time.GetUtcNow()));
        }

        return response;
    }

    // Retry-After comes either way round, and a date already in the past leaves the limiter where it is.
    private static TimeSpan? RetryAfter(HttpResponseMessage response, DateTimeOffset now) => response.Headers.RetryAfter switch
    {
        { Delta: { } delta } => delta,
        { Date: { } date } => date - now,
        _ => null,
    };
}