using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Profiles;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Profiles;

// Every profile trades at once, so "is the bot running" has one answer per profile and the list is where they are read.
// Starting one is deliberately not the same action as looking at one: switching the view re-scopes every screen, and
// "stop that profile" must not cost the user the screen they were on.
public class ProfileRunTests : IntegrationTest
{
    private async Task<Guid> AddProfileAsync(string name)
    {
        var added = await (await Client.PostAsJsonAsync("/api/profiles", new { Name = name })).Content
            .ReadFromJsonAsync<ProfileResponse>();
        return added!.Id;
    }

    private async Task<IReadOnlyList<ProfileResponse>> ListAsync() =>
        (await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles"))!;

    private async Task<ProfileResponse> ProfileAsync(Guid id) => (await ListAsync()).Single(p => p.Id == id);

    // Dry run skips the preflight, so these exercise the profile routing rather than a Steam session.
    private Task DryRunAsync() => Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });

    [Test]
    public async Task AProfileNobodyHasStarted_IsIdleInTheList()
    {
        await AddProfileAsync("Second");

        Assert.That(await ListAsync(), Has.All.Matches<ProfileResponse>(p => !p.Buying && !p.Selling));
    }

    [Test]
    public async Task StartingOneProfile_LeavesTheOthersIdle()
    {
        await DryRunAsync();
        var second = await AddProfileAsync("Second");

        await Client.PostAsync($"/api/profiles/{second}/buying/start", null);

        var profiles = await ListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(profiles.Single(p => p.Id == second).Buying, Is.True);
            Assert.That(profiles.Where(p => p.Id != second).Select(p => p.Buying), Has.All.False);
        }
    }

    // The whole point of addressing a profile by id: reaching it must not drag the user's screens along with it.
    [Test]
    public async Task StartingAProfileYouAreNotLookingAt_DoesNotMoveTheView()
    {
        await DryRunAsync();
        var viewedBefore = (await ListAsync()).Single(p => p.Viewed).Id;
        var second = await AddProfileAsync("Second");

        await Client.PostAsync($"/api/profiles/{second}/buying/start", null);

        Assert.That((await ListAsync()).Single(p => p.Viewed).Id, Is.EqualTo(viewedBefore));
    }

    [Test]
    public async Task StoppingAProfileYouAreNotLookingAt_StopsThatOne()
    {
        await DryRunAsync();
        var second = await AddProfileAsync("Second");
        await Client.PostAsync($"/api/profiles/{second}/selling/start", null);

        await Client.PostAsync($"/api/profiles/{second}/selling/stop", null);

        Assert.That((await ProfileAsync(second)).Selling, Is.False);
    }

    [Test]
    public async Task StartingAProfileThatDoesNotExist_IsNotFound()
    {
        await DryRunAsync();

        var response = await Client.PostAsync($"/api/profiles/{Guid.NewGuid()}/buying/start", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}