using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Infrastructure.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Infrastructure.Profiles;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Bot.GetPurchases;
using System.Net.Http.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

public sealed class PresenceWorkerTests
{
    private readonly AdvanceableClock _clock = new(new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly RecordingNotifier _notifier = new();
    private readonly FakeSteamToken _steam = new();
    private ClientAppHost _host = null!;
    private OperatorPresenceWorker _worker = null!;

    [SetUp]
    public async Task StartAsync()
    {
        _notifier.Clear();
        _host = await ClientAppHost.StartAsync(configureServices: services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(_clock);
            services.RemoveAll<IDesktopNotifier>();
            services.AddSingleton<IDesktopNotifier>(_notifier);
            services.RemoveAll<ISteamTokenProvider>();
            services.AddSingleton<ISteamTokenProvider>(_steam);
        });
        await _host.ConfirmCurrencyAsync();
        await _host.SetMarketKeyAsync();
        await _host.SetVerboseActivityAsync(true);
        _worker = new OperatorPresenceWorker(
            _host.Services.GetRequiredService<ProfileRuntimes>(), _clock, NullLogger<OperatorPresenceWorker>.Instance);
    }

    [TearDown]
    public async Task StopAsync()
    {
        _worker.Dispose();
        await _host.DisposeAsync();
    }

    [Test]
    public async Task AMarketThatCannotSeeUsOnline_WhileTrading_IsReportedAndToastedOnce_HoweverLongItStaysThatWay()
    {
        await _host.AddBuyItemViaDbAsync(Game.Cs2, "AK-47 | Redline (Field-Tested)");
        _host.SetBotBuying(true);

        await _worker.TickAsync(default);
        _clock.Advance(TimeSpan.FromMinutes(4));
        await _worker.TickAsync(default);
        _clock.Advance(TimeSpan.FromMinutes(4));
        await _worker.TickAsync(default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RowsAsync(PurchaseStatus.OnlineFailed), Is.EqualTo(1));
            Assert.That(_notifier.Count, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task AMarketThatCannotSeeUsOnline_WhileNothingTrades_IsReportedButNotToasted()
    {
        await _worker.TickAsync(default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RowsAsync(PurchaseStatus.OnlineFailed), Is.EqualTo(1));
            Assert.That(_notifier.Count, Is.Zero);
        }
    }

    [Test]
    public async Task AMarketThatSeesUsOnline_IsPingedEveryThreeMinutes_AndReportedOnlineOnce()
    {
        _steam.Token = "steam-access-token";
        _host.Wire.Given(PingNew).RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
            .WithBody("""{"success":true,"ping":"pong","online":true}"""));

        await _worker.TickAsync(default);
        _clock.Advance(TimeSpan.FromMinutes(2));
        await _worker.TickAsync(default);
        _clock.Advance(TimeSpan.FromMinutes(2));
        await _worker.TickAsync(default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_host.Wire.FindLogEntries(PingNew), Has.Count.EqualTo(2));
            Assert.That(await RowsAsync(PurchaseStatus.WentOnline), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ASingleTradeLinkRefusal_WhileTrading_IsNeitherReportedNorToasted()
    {
        await _host.AddBuyItemViaDbAsync(Game.Cs2, "AK-47 | Redline (Field-Tested)");
        _host.SetBotBuying(true);
        _steam.Token = "steam-access-token";
        _host.Wire.Given(PingNew).RespondWith(Refused);

        await _worker.TickAsync(default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RowsAsync(PurchaseStatus.OnlineFailed), Is.Zero);
            Assert.That(_notifier.Count, Is.Zero);
        }
    }

    [Test]
    public async Task ATradeLinkRefusalThatRepeats_WhileTrading_IsReportedAndToastedOnce()
    {
        await _host.AddBuyItemViaDbAsync(Game.Cs2, "AK-47 | Redline (Field-Tested)");
        _host.SetBotBuying(true);
        _steam.Token = "steam-access-token";
        _host.Wire.Given(PingNew).RespondWith(Refused);

        await _worker.TickAsync(default);
        _clock.Advance(TimeSpan.FromMinutes(4));
        await _worker.TickAsync(default);
        _clock.Advance(TimeSpan.FromMinutes(4));
        await _worker.TickAsync(default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RowsAsync(PurchaseStatus.OnlineFailed), Is.EqualTo(1));
            Assert.That(_notifier.Count, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ARefusalThatIsNotKnownToBeFlaky_IsReportedAtOnce()
    {
        _steam.Token = "steam-access-token";
        _host.Wire.Given(PingNew).RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
            .WithBody("""{"success":true,"online":false,"message":"account banned"}"""));

        await _worker.TickAsync(default);

        Assert.That(await RowsAsync(PurchaseStatus.OnlineFailed), Is.EqualTo(1));
    }

    [Test]
    public async Task ConnectingSteamAfterAPingFoundNone_GoesOnlineAtTheNextPoll_NotThreeMinutesLater()
    {
        _host.Wire.Given(PingNew).RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
            .WithBody("""{"success":true,"ping":"pong","online":true}"""));
        await _worker.TickAsync(default);

        _steam.Token = "steam-access-token";
        _clock.Advance(TimeSpan.FromSeconds(30));
        await _worker.TickAsync(default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_host.Wire.FindLogEntries(PingNew), Has.Count.EqualTo(1));
            Assert.That(await RowsAsync(PurchaseStatus.WentOnline), Is.EqualTo(1));
        }
    }

    private static IRequestBuilder PingNew => Request.Create().WithPath("/api/v2/ping-new").UsingPost();

    private static IResponseBuilder Refused => Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
        .WithBody("""{"success":true,"online":false,"message":"Invalid trade link"}""");

    private async Task<int> RowsAsync(string status) =>
        (await _host.Client.GetFromJsonAsync<IReadOnlyList<PurchaseLogResponse>>("/api/bot/purchases"))!.Count(p => p.Status == status);

    private sealed class FakeSteamToken : ISteamTokenProvider
    {
        public string? Token { get; set; }

        public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token);

        public Task<bool> IsConnectedAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token is not null);
    }

    private sealed class RecordingNotifier : IDesktopNotifier
    {
        public int Count { get; private set; }

        public void Notify(string title, string body) => Count++;

        public void Clear() => Count = 0;
    }
}