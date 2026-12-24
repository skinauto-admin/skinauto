using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.OpenExternal;

internal sealed class OpenExternalEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/open-external", HandleAsync).WithTags("Buying");

    private static NoContent HandleAsync(OpenExternalRequest request, OpenMarketLinkHandler handler)
    {
        handler.Handle(new OpenMarketLinkCommand(request.Url));
        return TypedResults.NoContent();
    }
}

internal sealed record OpenExternalRequest(string Url);