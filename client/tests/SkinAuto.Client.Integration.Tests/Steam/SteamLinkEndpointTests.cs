using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Infrastructure.Steam;
using SkinAuto.Client.Infrastructure.Steam.Auth;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Steam;
using SkinAuto.Client.Shell.Features.Steam.AddSteamAuthenticator;
using SkinAuto.Client.Shell.Features.Steam.BeginSteamQrLogin;
using SkinAuto.Client.Shell.Features.Steam.FinalizeSteamAuthenticator;
using SkinAuto.Client.Shell.Features.Steam.GetSteamLoginCode;
using SkinAuto.Client.Shell.Features.Steam.PollSteamLogin;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Steam;

public sealed class SteamLinkEndpointTests
{
    private FakeSteamApiHandler _steam = null!;
    private FakeSteamCommunityHandler _community = null!;
    private ClientAppHost _host = null!;

    private HttpClient Client => _host.Client;

    [SetUp]
    public async Task StartAsync()
    {
        _steam = new FakeSteamApiHandler();
        _community = new FakeSteamCommunityHandler();
        _host = await ClientAppHost.StartAsync(configureServices: services =>
        {
            services.AddHttpClient<SteamAuthClient>().ConfigurePrimaryHttpMessageHandler(() => _steam);
            services.AddHttpClient<SteamCommunityClient>().ConfigurePrimaryHttpMessageHandler(() => _community);
        });
    }

    [TearDown]
    public async Task StopAsync()
    {
        await _host.DisposeAsync();
        _steam.Dispose();
        _community.Dispose();
    }

    [Test]
    public async Task LinkingOverHttp_QrLoginThenAddThenFinalize_LeavesALinkedAuthenticatorThatMakesCodes()
    {
        var qr = await (await Client.PostAsync("/api/steam/login/qr", null)).Content.ReadFromJsonAsync<QrChallengeResponse>();
        _steam.LoginApproved = true;
        var poll = await Client.GetFromJsonAsync<LoginPollResponse>("/api/steam/login/poll");
        var add = await (await Client.PostAsync("/api/steam/authenticator/add", null)).Content.ReadFromJsonAsync<ActivationRequirementResponse>();
        var finalize = await (await Client.PostAsJsonAsync("/api/steam/authenticator/finalize", new { ActivationCode = "12345" }))
            .Content.ReadFromJsonAsync<FinalizeResponse>();
        var code = await Client.GetFromJsonAsync<LoginCodeResponse>("/api/steam/login-code");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(qr!.ChallengeUrl, Is.EqualTo(_steam.ChallengeUrl));
            Assert.That(poll!.Completed, Is.True);
            Assert.That(add!.Channel, Is.EqualTo("email"));
            Assert.That(finalize!.Finalized, Is.True);
            Assert.That(code!.Code, Has.Length.EqualTo(5));
            Assert.That(code.SecondsRemaining, Is.InRange(1, 30));
        }
    }

    [Test]
    public async Task AcknowledgingBackups_IsReflectedInTheStatusItReturns()
    {
        await LinkAsync();

        var status = await (await Client.PostAsync("/api/steam/backups/ack", null)).Content.ReadFromJsonAsync<SteamStatusResponse>();

        Assert.That(status!.BackupsAcknowledged, Is.True);
    }

    [Test]
    public async Task AddingAnAuthenticatorSteamRefuses_IsABadRequestWithItsReason()
    {
        await (await Client.PostAsync("/api/steam/login/qr", null)).Content.ReadAsStringAsync();
        _steam.LoginApproved = true;
        await Client.GetAsync("/api/steam/login/poll");
        _steam.AddEResult = "29";

        var response = await Client.PostAsync("/api/steam/authenticator/add", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.Content.ReadAsStringAsync(), Is.Not.Empty);
        }
    }

    [Test]
    public async Task ImportingAMaFileOverHttp_AfterSignIn_ReturnsALinkedStatus()
    {
        await Client.PostAsync("/api/steam/login/qr", null);
        _steam.LoginApproved = true;
        await Client.GetAsync("/api/steam/login/poll");

        var response = await Client.PostAsJsonAsync("/api/steam/authenticator/import", new { MaFile = MaFiles.Plain(_steam.SteamId) });
        var status = await response.Content.ReadFromJsonAsync<SteamStatusResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(status!.Linked, Is.True);
            Assert.That(status.BackupsAcknowledged, Is.False);
        }
    }

    [Test]
    public async Task ImportingSomethingThatIsNotAMaFile_IsABadRequestWithItsReason()
    {
        await Client.PostAsync("/api/steam/login/qr", null);
        _steam.LoginApproved = true;
        await Client.GetAsync("/api/steam/login/poll");

        var response = await Client.PostAsJsonAsync("/api/steam/authenticator/import", new { MaFile = "{ nope" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("isn't a .maFile"));
        }
    }

    [Test]
    public async Task AWrongPassword_IsABadRequestWithItsReason()
    {
        _steam.BeginCredentialsEResult = "5";

        var response = await Client.PostAsJsonAsync("/api/steam/login/credentials", new { Account = "user", Password = "wrong" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.Content.ReadAsStringAsync(), Is.Not.Empty);
        }
    }

    [Test]
    public async Task CredentialsLogin_ReturnsTheGuardChannelsSteamAsksFor()
    {
        _steam.Guards = [3];

        var response = await Client.PostAsJsonAsync("/api/steam/login/credentials", new { Account = "user", Password = "right" });
        var body = await response.Content.ReadFromJsonAsync<CredentialChallengeBody>();

        Assert.That(body!.Guards, Is.EqualTo([3]));
    }

    [Test]
    public async Task AGuardCodeWithNoLoginInProgress_IsABadRequest()
    {
        var response = await Client.PostAsJsonAsync("/api/steam/login/guard-code", new { Channel = 2, Code = "ABCDE" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task ALoginCodeBeforeLinking_IsRefused()
    {
        var response = await Client.GetAsync("/api/steam/login-code");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("No Steam authenticator is linked"));
        }
    }

    [Test]
    public async Task TheRevocationCodeBeforeLinking_IsRefused()
    {
        var response = await Client.GetAsync("/api/steam/revocation-code");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("No Steam authenticator is linked"));
        }
    }

    private async Task LinkAsync()
    {
        await Client.PostAsync("/api/steam/login/qr", null);
        _steam.LoginApproved = true;
        await Client.GetAsync("/api/steam/login/poll");
        await Client.PostAsync("/api/steam/authenticator/add", null);
        await Client.PostAsJsonAsync("/api/steam/authenticator/finalize", new { ActivationCode = "12345" });
    }

    private sealed record CredentialChallengeBody(IReadOnlyList<int> Guards);
}