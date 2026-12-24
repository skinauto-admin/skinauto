using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Sending.GetPendingConfirmations;
using SkinAuto.Client.Shell.Features.Sending.GetTradeLog;
using SkinAuto.Client.Shell.Features.Steam;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Steam;

public class SteamEndpointsTests : IntegrationTest
{
    [Test]
    public async Task Status_Unlinked_ReportsNotLinked()
    {
        var status = await Client.GetFromJsonAsync<SteamStatusResponse>("/api/steam/status");

        Assert.That(status!.Linked, Is.False);
        Assert.That(status.SteamId, Is.Null);
        Assert.That(status.BackupsAcknowledged, Is.False);
    }

    [Test]
    public async Task Status_Linked_ReportsSteamId()
    {
        await Host.LinkSteamAsync(steamId: 76561197960287930);

        var status = await Client.GetFromJsonAsync<SteamStatusResponse>("/api/steam/status");

        Assert.That(status!.Linked, Is.True);
        Assert.That(status.SteamId, Is.EqualTo("76561197960287930"));
    }

    [Test]
    public async Task TradeLog_ReturnsSeededRows()
    {
        await Host.SeedTradeLogAsync("111", TradeStatus.Confirmed);
        await Host.SeedTradeLogAsync("222", TradeStatus.UnmatchedHeld, partner: "bot9");

        var entries = await Client.GetFromJsonAsync<List<TradeLogResponse>>("/api/trade-log");

        Assert.That(entries, Has.Count.EqualTo(2));
        Assert.That(entries!.Select(e => e.TradeOfferId), Does.Contain("111").And.Contain("222"));
    }

    [Test]
    public async Task PendingConfirmations_WhenNotReady_IsEmpty()
    {
        var pending = await Client.GetFromJsonAsync<List<PendingConfirmationResponse>>("/api/steam/confirmations/pending");

        Assert.That(pending, Is.Empty);
    }

    [Test]
    public async Task ResolveConfirmation_UnknownAction_IsRejected()
    {
        var response = await Client.PostAsync("/api/steam/confirmations/777/maybe", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.MessageAsync(), Is.EqualTo("action must be 'allow' or 'deny'."));
        }
    }

    [Test]
    public async Task ResolveConfirmation_NoLongerPendingOnSteam_IsBadRequest()
    {
        await Host.SeedTradeLogAsync("777", TradeStatus.UnmatchedHeld);

        var response = await Client.PostAsync("/api/steam/confirmations/777/allow", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("no longer pending"));
    }

    [Test]
    public async Task Unlink_RevertsToUnlinked()
    {
        await Host.LinkSteamAsync();

        var response = await Client.PostAsync("/api/steam/unlink", null);
        var status = await response.Content.ReadFromJsonAsync<SteamStatusResponse>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(status!.Linked, Is.False);
    }

    [Test]
    public async Task Backup_ExportThenImport_RoundTripsOverHttp()
    {
        await Host.SeedSteamSecretsAsync();
        await Host.ConnectSteamAsync();

        var export = await Client.PostAsJsonAsync("/api/backup/export", new { passphrase = "correct horse" });
        var bytes = await export.Content.ReadAsByteArrayAsync();

        Assert.That(export.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(export.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/octet-stream"));
        Assert.That(bytes, Is.Not.Empty);

        await Host.ResetStateAsync();
        var import = await Client.PostAsJsonAsync("/api/backup/import",
            new { passphrase = "correct horse", backup = Convert.ToBase64String(bytes) });
        var status = await import.Content.ReadFromJsonAsync<SteamStatusResponse>();

        Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(status!.Linked, Is.True);
        Assert.That(status.BackupsAcknowledged, Is.True);
    }

    [Test]
    public async Task Backup_ImportOfAnAccountAlreadyHere_IsRefusedOverHttp_WithTheReason()
    {
        await Host.SeedSteamSecretsAsync();
        await Host.ConnectSteamAsync();
        var bytes = await (await Client.PostAsJsonAsync("/api/backup/export", new { passphrase = "pw" })).Content.ReadAsByteArrayAsync();

        var import = await Client.PostAsJsonAsync("/api/backup/import", new { passphrase = "pw", backup = Convert.ToBase64String(bytes) });

        using (Assert.EnterMultipleScope())
        {
            Assert.That((int)import.StatusCode, Is.InRange(400, 499));
            Assert.That(await import.Content.ReadAsStringAsync(), Does.Contain("already on the"));
        }
    }

    [Test]
    public async Task Backup_Export_NothingToBackUp_ReturnsBadRequest()
    {
        var response = await Client.PostAsJsonAsync("/api/backup/export", new { passphrase = "pass" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.MessageAsync(), Is.EqualTo("Nothing to back up yet. Connect Steam or add a market key first."));
        }
    }

    [Test]
    public async Task Backup_Import_WrongPassphrase_ReturnsBadRequest()
    {
        await Host.SeedSteamSecretsAsync();
        await Host.ConnectSteamAsync();
        var export = await Client.PostAsJsonAsync("/api/backup/export", new { passphrase = "right" });
        var bytes = await export.Content.ReadAsByteArrayAsync();

        var import = await Client.PostAsJsonAsync("/api/backup/import",
            new { passphrase = "wrong", backup = Convert.ToBase64String(bytes) });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await import.MessageAsync(), Is.EqualTo("Invalid passphrase or corrupted backup."));
        }
    }

    [Test]
    public async Task Backup_Import_InvalidBase64_ReturnsBadRequest()
    {
        var import = await Client.PostAsJsonAsync("/api/backup/import",
            new { passphrase = "pass", backup = "not-valid-base64!!!" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await import.MessageAsync(), Is.EqualTo("Invalid backup file."));
        }
    }
}