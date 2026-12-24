using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Settings;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Settings;

// The setup wizard's "Done" used to live in the webview's storage, which a shipped build loses on every launch because
// the UI is served on a new port each time. Kept with the app's settings, it has to survive a restart.
public class OnboardingDismissalTests
{
    [Test]
    public async Task Dismissing_SurvivesARestart()
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-it-{Guid.NewGuid():N}");
        try
        {
            HttpStatusCode dismissed;
            await using (var first = await ClientAppHost.StartAsync(dataDirectory))
            {
                dismissed = (await first.Client.PostAsync("/api/settings/onboarding/dismiss", null)).StatusCode;
            }

            await using var second = await ClientAppHost.StartAsync(dataDirectory);
            var settings = await second.Client.GetFromJsonAsync<SettingsResponse>("/api/settings");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(dismissed, Is.EqualTo(HttpStatusCode.NoContent));
                Assert.That(settings!.OnboardingDismissed, Is.True);
            }
        }
        finally
        {
            Directory.Delete(dataDirectory, recursive: true);
        }
    }
}