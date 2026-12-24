using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports.Operators;

namespace SkinAuto.Client.Infrastructure.Operators;

// The shortest enabled cadence, so a fast venue is not slowed to a slow one's budget. Over-polling the slow venue only
// wastes calls - its own rate limiter still spaces every request - which is why the plain minimum is safe. Per-venue
// due times are worth their bookkeeping only once a second venue exists.
internal static class OperatorCadence
{
    // Nothing enabled - or nobody signed in: keep the loop alive so re-enabling a venue is noticed promptly.
    public static readonly TimeSpan Idle = TimeSpan.FromSeconds(10);

    public static async Task<TimeSpan> NextTickAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var operators = services.GetRequiredService<IOperatorRegistry>().All;
        var configs = await services.GetRequiredService<OperatorConfigs>().ForAllAsync(operators, cancellationToken);
        var enabled = configs.Where(c => c.Enabled).ToList();
        return enabled.Count == 0 ? Idle : enabled.Min(c => c.PollInterval);
    }
}