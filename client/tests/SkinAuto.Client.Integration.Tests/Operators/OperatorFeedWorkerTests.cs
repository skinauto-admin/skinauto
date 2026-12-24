using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SkinAuto.Client.Infrastructure.Accounts;
using SkinAuto.Client.Infrastructure.Operators;
using SkinAuto.Client.Infrastructure.Profiles;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Operators;

// The feed worker starts before the bootstrapper picks a profile, so its first ticks run with none on screen. It is a
// BackgroundService: an exception escaping its loop stops the whole host, which is how a first tick with no profile turned
// into an app that would not start.
public class OperatorFeedWorkerTests : IntegrationTest
{
    [Test]
    public async Task Sync_BeforeAProfileIsViewed_DoesNothingRatherThanStoppingTheHost()
    {
        ClearViewedProfile();

        var logger = new Mock<ILogger<OperatorFeedWorker>>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var worker = Worker(logger.Object);

        await worker.StartAsync(CancellationToken.None);
        // Since .NET 10 a BackgroundService runs ExecuteAsync on the thread pool, so StartAsync returns before the first
        // tick; stopping at once could cancel a loop that never ran, which ends Canceled and proves nothing. The next tick is
        // 5 s away, so this leaves time for the first one and no other.
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        var aliveAfterTheFirstTick = worker.ExecuteTask is { IsCompleted: false };
        await worker.StopAsync(CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(aliveAfterTheFirstTick, Is.True);
            Assert.That(worker.ExecuteTask!.IsFaulted, Is.False);
            Assert.That(logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)), Is.Empty);
        }
    }

    private OperatorFeedWorker Worker(ILogger<OperatorFeedWorker> logger) =>
        new(Host.Services.GetRequiredService<IServiceScopeFactory>(),
            Host.Services.GetRequiredService<ProfileRuntimes>(),
            logger);

    private void ClearViewedProfile() =>
        Host.Services.GetRequiredService<ActiveProfileStore>().SetProfile(null);
}