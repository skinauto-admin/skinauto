using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Bot.Commands;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Shell.Endpoints;
using SkinAuto.Client.Shell.Features.Bot;

namespace SkinAuto.Client.Shell.Features.Profiles.RunProfile;

// Starting and stopping a profile you are not looking at. /api/bot/* already does this for the profile on screen, but
// switching the view to reach another one re-scopes every screen the user has open - "stop that one" must not mean
// "look at that one".
internal sealed class RunProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/profiles/{id:guid}/buying/start", (Guid id, HttpContext http, CancellationToken cancellationToken) =>
            RunAsync(id, http, (StartBuyingHandler h) => h.HandleAsync(cancellationToken), cancellationToken)).WithTags("Profiles");
        app.MapPost("/api/profiles/{id:guid}/buying/stop", (Guid id, HttpContext http, CancellationToken cancellationToken) =>
            RunAsync(id, http, (StopBuyingHandler h) => h.HandleAsync(cancellationToken), cancellationToken)).WithTags("Profiles");
        app.MapPost("/api/profiles/{id:guid}/selling/start", (Guid id, HttpContext http, CancellationToken cancellationToken) =>
            RunAsync(id, http, (StartSellingHandler h) => h.HandleAsync(cancellationToken), cancellationToken)).WithTags("Profiles");
        app.MapPost("/api/profiles/{id:guid}/selling/stop", (Guid id, HttpContext http, CancellationToken cancellationToken) =>
            RunAsync(id, http, (StopSellingHandler h) => h.HandleAsync(cancellationToken), cancellationToken)).WithTags("Profiles");
    }

    // The handler is resolved only after the scope has been pointed at the profile in the route. It, the bot state under
    // it and the log it writes to are all per profile, so taking it as an endpoint parameter would bind the one on screen.
    private static async Task<Results<Ok<BotStatusResponse>, NotFound>> RunAsync<THandler>(
        Guid profileId, HttpContext http, Func<THandler, Task<BotStatusView>> run, CancellationToken cancellationToken)
        where THandler : notnull
    {
        var services = http.RequestServices;
        services.GetRequiredService<ProfileScope>().SwitchTo(profileId);
        if (await services.GetRequiredService<IProfileStore>().FindAsync(profileId, cancellationToken) is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(BotStatusResponse.From(await run(services.GetRequiredService<THandler>())));
    }
}