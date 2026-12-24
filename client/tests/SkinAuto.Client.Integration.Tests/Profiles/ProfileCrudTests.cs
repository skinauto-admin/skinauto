using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Buying;
using SkinAuto.Client.Shell.Features.Profiles;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Profiles;

public class ProfileCrudTests : IntegrationTest
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private Task<IReadOnlyList<ProfileResponse>?> ProfilesAsync() =>
        Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles");

    private Task<HttpResponseMessage> AddAsync(string name) =>
        Client.PostAsJsonAsync("/api/profiles", new { Name = name });

    [Test]
    public async Task AnAccountStartsWithOneProfile_AndItIsTheOneBeingViewed()
    {
        var profiles = await ProfilesAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profiles!, Has.Count.EqualTo(1));
            Assert.That(profiles![0].Name, Is.EqualTo("Default"));
            Assert.That(profiles[0].Viewed, Is.True);
        }
    }

    [Test]
    public async Task AddedProfiles_AreListedOldestFirst()
    {
        await AddAsync("Second");
        await AddAsync("Third");

        Assert.That((await ProfilesAsync())!.Select(p => p.Name), Is.EqualTo(["Default", "Second", "Third"]));
    }

    // "Main" and "main" are the same name to whoever is reading the selector, which is the only reason the check exists.
    [Test]
    public async Task AProfileName_CannotRepeatAnother_WhateverItsCasing()
    {
        await AddAsync("Main");

        var clash = await AddAsync("  main  ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(clash.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await clash.Content.ReadAsStringAsync(), Does.Contain("already have a profile"));
        }
    }

    [Test]
    public async Task Renaming_ChangesNothingElse()
    {
        var added = await (await AddAsync("Typo")).Content.ReadFromJsonAsync<ProfileResponse>();

        var renamed = await Client.PutAsJsonAsync($"/api/profiles/{added!.Id}", new { Name = "Fixed" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(renamed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await renamed.Content.ReadFromJsonAsync<ProfileResponse>())!.Id, Is.EqualTo(added.Id));
            Assert.That((await ProfilesAsync())!.Select(p => p.Name), Does.Contain("Fixed").And.Not.Contains("Typo"));
        }
    }

    // The whole point of the selector: the same endpoints, a different profile's rows.
    [Test]
    public async Task ViewingAnotherProfile_ShowsThatProfilesBuyList()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash);
        var second = await (await AddAsync("Second")).Content.ReadFromJsonAsync<ProfileResponse>();

        await Client.PostAsync($"/api/profiles/{second!.Id}/view", null);
        var onSecond = await Client.GetFromJsonAsync<IReadOnlyList<BuyItemResponse>>("/api/buying");

        Assert.That(onSecond!, Is.Empty);
    }

    [Test]
    public async Task SwitchingBackShowsTheOriginalRowsAgain()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash);
        var first = (await ProfilesAsync())![0];
        var second = await (await AddAsync("Second")).Content.ReadFromJsonAsync<ProfileResponse>();

        await Client.PostAsync($"/api/profiles/{second!.Id}/view", null);
        await Client.PostAsync($"/api/profiles/{first.Id}/view", null);
        var back = await Client.GetFromJsonAsync<IReadOnlyList<BuyItemResponse>>("/api/buying");

        Assert.That(back!.Select(i => i.MarketHashName), Is.EqualTo([Hash]));
    }

    // A request the SPA sent just before a switch names its profile, so it is answered for that profile, not the new one.
    [Test]
    public async Task ARequestNamingAProfile_IsAnsweredForIt_WhateverIsViewed()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash);
        var first = (await ProfilesAsync())![0];
        var second = await (await AddAsync("Second")).Content.ReadFromJsonAsync<ProfileResponse>();
        await Client.PostAsync($"/api/profiles/{second!.Id}/view", null);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/buying");
        request.Headers.Add("X-Profile-Id", first.Id.ToString());
        var onFirst = await (await Client.SendAsync(request)).Content.ReadFromJsonAsync<IReadOnlyList<BuyItemResponse>>();

        Assert.That(onFirst!.Select(i => i.MarketHashName), Is.EqualTo([Hash]));
    }

    [Test]
    public async Task ARequestNamingAnUnknownProfile_FallsBackToTheViewedOne()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/buying");
        request.Headers.Add("X-Profile-Id", Guid.NewGuid().ToString());
        var rows = await (await Client.SendAsync(request)).Content.ReadFromJsonAsync<IReadOnlyList<BuyItemResponse>>();

        Assert.That(rows!.Select(i => i.MarketHashName), Is.EqualTo([Hash]));
    }

    [Test]
    public async Task DeletingAProfile_RemovesItAndLeavesTheOthers()
    {
        var second = await (await AddAsync("Second")).Content.ReadFromJsonAsync<ProfileResponse>();

        var deleted = await Client.DeleteAsync($"/api/profiles/{second!.Id}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That((await ProfilesAsync())!.Select(p => p.Name), Is.EqualTo(["Default"]));
        }
    }

    // Nowhere to keep items, keys or lists - and it would leave the app with no profile to open a scope on at all.
    [Test]
    public async Task TheLastProfile_CannotBeDeleted()
    {
        var only = (await ProfilesAsync())![0];

        var refused = await Client.DeleteAsync($"/api/profiles/{only.Id}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await refused.Content.ReadAsStringAsync(), Does.Contain("only profile"));
        }
    }

    // Deleting what you are looking at has to leave you looking at something.
    [Test]
    public async Task DeletingTheViewedProfile_MovesTheViewToWhatIsLeft()
    {
        var first = (await ProfilesAsync())![0];
        var second = await (await AddAsync("Second")).Content.ReadFromJsonAsync<ProfileResponse>();
        await Client.PostAsync($"/api/profiles/{second!.Id}/view", null);

        await Client.DeleteAsync($"/api/profiles/{second.Id}");

        var remaining = await ProfilesAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(remaining!, Has.Count.EqualTo(1));
            Assert.That(remaining![0].Id, Is.EqualTo(first.Id));
            Assert.That(remaining[0].Viewed, Is.True);
        }
    }

    [Test]
    public async Task ABlankName_IsRefused()
    {
        var refused = await AddAsync("   ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await refused.ProblemDetailAsync(), Is.EqualTo("Profile name must be provided."));
            Assert.That(await Client.CountAsync("/api/profiles"), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ANameOverFortyCharacters_IsRefused_WithTheLimit_AndAddsNothing()
    {
        var refused = await AddAsync(new string('x', Profile.NameMaxLength + 1));
        var profiles = await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await refused.Content.ReadAsStringAsync(), Does.Contain("40 characters"));
            Assert.That(profiles, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task ANameOfExactlyFortyCharacters_PaddedWithSpaces_IsTrimmedAndAccepted()
    {
        var name = new string('y', Profile.NameMaxLength);

        var added = await AddAsync($"  {name}  ");
        var profiles = await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(added.IsSuccessStatusCode, Is.True);
            Assert.That(profiles!.Select(p => p.Name), Does.Contain(name));
        }
    }
}