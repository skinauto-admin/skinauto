using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Sending;

public sealed class DeliveryRestartTests
{
    private const long Asset = 123456789L;

    private string _dataDirectory = null!;

    [SetUp]
    public void SetUp() =>
        _dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-delivery-restart-{Guid.NewGuid():N}");

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    [Test]
    public async Task OfferSentBeforeTheAppStopped_StillBlocksASecondOfferAfterARestart()
    {
        var sentAt = DateTimeOffset.UtcNow;
        await using (var first = await ClientAppHost.StartAsync(_dataDirectory))
        {
            using var scope = first.CreateScope();
            await scope.ServiceProvider.GetRequiredService<OutstandingDeliveries>()
                .RememberAsync([Asset], new TradeOfferId("99001"), sentAt);
        }

        await using var restarted = await ClientAppHost.StartAsync(_dataDirectory);
        using var after = restarted.CreateScope();
        var live = await after.ServiceProvider.GetRequiredService<OutstandingDeliveries>().FindAsync([Asset]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(live?.Offer.Value, Is.EqualTo("99001"));
            Assert.That(live!.IsStale(sentAt.AddMinutes(1)), Is.False);
        }
    }

    [Test]
    public async Task RefusalBeforeTheAppStopped_StillCoolsDownAfterARestart()
    {
        var refusedAt = DateTimeOffset.UtcNow;
        await using (var first = await ClientAppHost.StartAsync(_dataDirectory))
        {
            using var scope = first.CreateScope();
            await scope.ServiceProvider.GetRequiredService<OutstandingDeliveries>().RememberRefusalAsync([Asset], refusedAt);
        }

        await using var restarted = await ClientAppHost.StartAsync(_dataDirectory);
        using var after = restarted.CreateScope();

        Assert.That(
            await after.ServiceProvider.GetRequiredService<OutstandingDeliveries>().RefusedRecentlyAsync([Asset], refusedAt.AddMinutes(1)),
            Is.True);
    }
}