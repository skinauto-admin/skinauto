using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.DeviceBackup.ExportDeviceBackup;

internal sealed class ExportDeviceBackupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/backup/export", HandleAsync).WithTags("Backup");

    private static async Task<Results<FileContentHttpResult, BadRequest<string>>> HandleAsync(
        DeviceBackupExportRequest request,
        IDeviceBackupService backups,
        CancellationToken cancellationToken)
    {
        try
        {
            var backup = await backups.ExportAsync(request.Passphrase, cancellationToken);
            return TypedResults.File(backup, "application/octet-stream", "skinauto-device-backup.encb");
        }
        catch (InvalidOperationException e)
        {
            return TypedResults.BadRequest(e.Message);
        }
    }
}