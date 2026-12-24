using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Steam;

// Steam only: the venue is asked nothing here unless a trade confirmation is pending, and then briefly. Delivery used to
// ride this loop and stalled every confirmation - a manual purchase included - behind a rate-limited market.csgo.com.
internal sealed class ConfirmationPollWorker(ProfileRuntimes runtimes, ILogger<ConfirmationPollWorker> logger)
    : ProfilePollWorker(runtimes, logger)
{
    protected override string Name => "Confirmation poll";

    protected override TimeSpan Interval => TimeSpan.FromSeconds(5);

    protected override Task PassAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<ConfirmationCoordinator>().RunAsync(cancellationToken);
}