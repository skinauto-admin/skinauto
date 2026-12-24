using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Profiles.DeleteProfile;

internal sealed class DeleteProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/profiles/{id:guid}", HandleAsync).WithTags("Profiles");

    private static async Task<NoContent> HandleAsync(Guid id, DeleteProfileHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }
}