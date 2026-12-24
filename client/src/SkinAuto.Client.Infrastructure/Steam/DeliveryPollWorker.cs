using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Steam;

// Handovers are time-critical in minutes, not seconds, and the venue's rate limit is not worth spending on a queue that
// is empty almost always. Its own loop, so a slow venue delays only this. Order against the confirmation poll does not
// matter: a delivery confirms its own offer, and the poll leaves an offer_created row's confirmation to it.
internal sealed class DeliveryPollWorker(ProfileRuntimes runtimes, ILogger<DeliveryPollWorker> logger)
    : ProfilePollWorker(runtimes, logger)
{
    protected override string Name => "Delivery poll";

    protected override TimeSpan Interval => TimeSpan.FromSeconds(20);

    protected override async Task PassAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<DeliveryCoordinator>().RunAsync(cancellationToken);
        await services.GetRequiredService<ReceiveCoordinator>().RunAsync(cancellationToken);
    }
}