using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.ImportSteamMaFile;

internal sealed class ImportSteamMaFileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/authenticator/import", HandleAsync).WithTags("Steam");

    private static async Task<Results<Ok<SteamStatusResponse>, BadRequest<string>>> HandleAsync(
        ImportMaFileRequest request, ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        try
        {
            await authenticator.ImportMaFileAsync(new MaFileUpload(request.MaFile, request.Manifest, request.Passphrase, request.FileName), cancellationToken);
            return TypedResults.Ok(SteamStatusResponse.From(await authenticator.GetStatusAsync(cancellationToken)));
        }
        catch (InvalidOperationException e)
        {
            return TypedResults.BadRequest(e.Message);
        }
    }
}