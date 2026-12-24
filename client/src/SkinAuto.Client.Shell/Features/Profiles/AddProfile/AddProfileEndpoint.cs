using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Profiles.AddProfile;

internal sealed class AddProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/profiles", HandleAsync).WithTags("Profiles");

    private static async Task<Ok<ProfileResponse>> HandleAsync(
        ProfileNameRequest request, AddProfileHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(ProfileResponse.From(await handler.HandleAsync(new AddProfileCommand(request.Name), cancellationToken)));
}