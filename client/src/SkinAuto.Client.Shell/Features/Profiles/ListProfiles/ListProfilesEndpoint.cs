using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Profiles.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Profiles.ListProfiles;

internal sealed class ListProfilesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/profiles", HandleAsync).WithTags("Profiles");

    private static async Task<Ok<IReadOnlyList<ProfileResponse>>> HandleAsync(
        ListProfilesHandler handler, CancellationToken cancellationToken)
    {
        var profiles = await handler.HandleAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<ProfileResponse>>([.. profiles.Select(ProfileResponse.From)]);
    }
}