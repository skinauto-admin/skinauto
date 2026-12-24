using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Settings;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Settings;

public class SettingsEndpointTests : IntegrationTest
{
    [Test]
    public async Task Get_FirstRead_ReturnsDefaults()
    {
        var settings = await Client.GetFromJsonAsync<SettingsResponse>("/api/settings");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings!.Language, Is.EqualTo("en"));
            Assert.That(settings.VerboseActivity, Is.False);
            Assert.That(settings.ActivityCollapsed, Is.True);
            Assert.That(settings.NotificationsEnabled, Is.True);
            // On by default: a Windows user closing the window should not flatten their book to do it.
            Assert.That(settings.KeepRunningOnClose, Is.True);
            Assert.That(settings.SteamConnected, Is.False);
            Assert.That(settings.OnboardingDismissed, Is.False);
        }
    }

    [Test]
    public async Task Update_ValidValues_PersistsAndReflectsBack()
    {
        var response = await Client.PutAsJsonAsync("/api/settings", new
        {
            Language = "de",
            VerboseActivity = true,
            ActivityCollapsed = true,
            NotificationsEnabled = true,
            KeepRunningOnClose = true,
        });
        var updated = await response.Content.ReadFromJsonAsync<SettingsResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(updated!.Language, Is.EqualTo("de"));
            Assert.That(updated.VerboseActivity, Is.True);
        }

        var reread = await Client.GetFromJsonAsync<SettingsResponse>("/api/settings");
        Assert.That(reread!.Language, Is.EqualTo("de"));
    }

    [Test]
    public async Task Update_KeepRunningOnClose_PersistsAndReflectsBack()
    {
        var response = await Client.PutAsJsonAsync("/api/settings", new
        {
            Language = "en",
            VerboseActivity = false,
            ActivityCollapsed = false,
            NotificationsEnabled = true,
            KeepRunningOnClose = false,
        });
        var updated = await response.Content.ReadFromJsonAsync<SettingsResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(updated!.KeepRunningOnClose, Is.False);
            Assert.That((await Client.GetFromJsonAsync<SettingsResponse>("/api/settings"))!.KeepRunningOnClose, Is.False);
        }
    }

    // The frontend hides the close-behaviour toggle off this rather than testing the platform, so it has to answer for
    // the build that is actually running. Windows is the only platform with a tray backend today, and asserting that
    // correspondence rather than a fixed value is what makes this meaningful on the Linux CI leg as well as on a dev box.
    [Test]
    public async Task Get_ReportsTraySupport_MatchingThePlatform()
    {
        var settings = await Client.GetFromJsonAsync<SettingsResponse>("/api/settings");

        Assert.That(settings!.TraySupported, Is.EqualTo(OperatingSystem.IsWindows()));
    }

    // The PUT replaces the whole object, so an omitted flag used to be written as the request DTO's default - turning a
    // user who had chosen "quit on close" back to keeping the app running. A caller that cannot send the full object has
    // to be refused instead, and whatever the user chose has to still be there afterwards.
    [Test]
    public async Task Update_OmittingKeepRunningOnClose_IsRejectedAndChangesNothing()
    {
        await Client.PutAsJsonAsync("/api/settings", new
        {
            Language = "en",
            VerboseActivity = false,
            ActivityCollapsed = false,
            NotificationsEnabled = true,
            KeepRunningOnClose = false,
        });

        var response = await Client.PutAsJsonAsync("/api/settings", new
        {
            Language = "en",
            VerboseActivity = false,
            ActivityCollapsed = false,
            NotificationsEnabled = true,
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That((await Client.GetFromJsonAsync<SettingsResponse>("/api/settings"))!.KeepRunningOnClose, Is.False);
        }
    }

    [Test]
    public async Task Update_BlankLanguage_Returns422()
    {
        var response = await Client.PutAsJsonAsync("/api/settings", new
        {
            Language = "   ",
            VerboseActivity = false,
            ActivityCollapsed = false,
            NotificationsEnabled = true,
            KeepRunningOnClose = true,
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("Language must be provided."));
            Assert.That((await Client.JsonAsync("/api/settings")).GetProperty("language").GetString(), Is.EqualTo("en"));
        }
    }
}