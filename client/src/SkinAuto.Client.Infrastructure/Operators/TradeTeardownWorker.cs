using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Operators;

// Takes every profile's orders and listings down on a graceful stop. Registered ahead of the trading workers on purpose:
// the host stops services in reverse, so this runs once their in-flight passes have unwound and no pass can place a
// new order behind it.
internal sealed class TradeTeardownWorker(ProfileRuntimes runtimes) : IHostedService
{
    // Room for ShutdownTeardown's retries against a market that is slow to answer.
    public static readonly TimeSpan Budget = TimeSpan.FromMinutes(3);

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // Own fresh budget rather than the host's shutdown token, which is often already spent by the time the trading
        // workers have unwound: a cancelled token would abort the cancel calls and leave real money resting.
        using var cleanup = new CancellationTokenSource(Budget);
        await runtimes.ForEachAsync(
            services => services.GetRequiredService<ShutdownTeardown>().TakeDownAsync(cleanup.Token),
            cleanup.Token);
    }
}