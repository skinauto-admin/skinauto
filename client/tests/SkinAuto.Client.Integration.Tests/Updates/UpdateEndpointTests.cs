using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Updates;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Updates;

public class UpdateEndpointTests : IntegrationTest
{
    [Test]
    public async Task Get_WithNothingNewer_HasNoVersion()
    {
        var update = await Client.GetFromJsonAsync<UpdateDto>("/api/update");

        Assert.That(update!.Version, Is.Null);
    }

    [Test]
    public async Task Check_StagesTheRelease_AndGetReportsIt()
    {
        Host.UpdateInstaller.Available = new AvailableUpdate("9.9.9", "notes");
        using (var scope = Host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<CheckForUpdateHandler>().HandleAsync(default);
        }

        var update = await Client.GetFromJsonAsync<UpdateDto>("/api/update");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(update!.Version, Is.EqualTo("9.9.9"));
            Assert.That(update.Notes, Is.EqualTo("notes"));
            Assert.That(Host.UpdateInstaller.StageCalls, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ApplyNow_InvokesInstaller_AndReportsResult()
    {
        var response = await Client.PostAsync("/api/update/apply", null);
        var applied = await response.Content.ReadFromJsonAsync<bool>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(applied, Is.True);
        Assert.That(Host.UpdateInstaller.ApplyCalls, Is.EqualTo(1));
        Assert.That(Host.UpdateInstaller.ApplyOnExitCalls, Is.EqualTo(0));
    }

    [Test]
    public async Task ApplyNow_WithNothingToApply_ReportsFalse_AndDoesNotDeferToExit()
    {
        Host.UpdateInstaller.Applies = false;

        var response = await Client.PostAsync("/api/update/apply", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await response.Content.ReadFromJsonAsync<bool>(), Is.False);
            Assert.That(Host.UpdateInstaller.ApplyOnExitCalls, Is.Zero);
        }
    }
}

internal sealed record UpdateDto(string? Version, string? Notes);