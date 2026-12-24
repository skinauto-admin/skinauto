using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Profiles.ViewProfile;

internal sealed class ViewProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/profiles/{id:guid}/view", HandleAsync).WithTags("Profiles");

    private static async Task<Ok<ProfileResponse>> HandleAsync(
        Guid id, ViewProfileHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(ProfileResponse.From(await handler.HandleAsync(id, cancellationToken)));
}