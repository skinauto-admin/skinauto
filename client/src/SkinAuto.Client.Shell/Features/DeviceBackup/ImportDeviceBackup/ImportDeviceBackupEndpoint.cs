using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Shell.Endpoints;
using SkinAuto.Client.Shell.Features.Steam;

namespace SkinAuto.Client.Shell.Features.DeviceBackup.ImportDeviceBackup;

internal sealed class ImportDeviceBackupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/backup/import", HandleAsync).WithTags("Backup");

    private static async Task<Results<Ok<SteamStatusResponse>, BadRequest<string>>> HandleAsync(
        DeviceBackupImportRequest request,
        IDeviceBackupService backups,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        byte[] backup;
        if (string.IsNullOrWhiteSpace(request.Passphrase))
        {
            // Without this the passphrase reaches key derivation as null and leaves as an unhandled exception, so someone
            // who simply forgot to type it is told "an unexpected error occurred" - about the one mistake they can fix.
            return TypedResults.BadRequest("Enter the passphrase you chose when you exported this backup.");
        }

        try
        {
            backup = Convert.FromBase64String(request.Backup);
        }
        catch (FormatException)
        {
            return TypedResults.BadRequest("Invalid backup file.");
        }

        try
        {
            await backups.ImportAsync(backup, request.Passphrase, cancellationToken);

            // The import may have created the profile it restored into and moved the view there, so the status it reports
            // has to come from that profile - the authenticator is per profile, and resolving it before the import would
            // bind whichever profile the request started on.
            var services = http.RequestServices;
            services.GetRequiredService<ProfileScope>().SwitchTo(services.GetRequiredService<IViewedProfile>().Current!.Value);
            var authenticator = services.GetRequiredService<ISteamAuthenticator>();
            return TypedResults.Ok(SteamStatusResponse.From(await authenticator.GetStatusAsync(cancellationToken)));
        }
        catch (InvalidOperationException e)
        {
            return TypedResults.BadRequest(e.Message);
        }
    }
}