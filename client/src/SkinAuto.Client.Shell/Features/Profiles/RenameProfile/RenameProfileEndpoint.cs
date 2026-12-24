using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Profiles.RenameProfile;

internal sealed class RenameProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/api/profiles/{id:guid}", HandleAsync).WithTags("Profiles");

    private static async Task<Ok<ProfileResponse>> HandleAsync(
        Guid id, ProfileNameRequest request, RenameProfileHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(ProfileResponse.From(await handler.HandleAsync(new RenameProfileCommand(id, request.Name), cancellationToken)));
}