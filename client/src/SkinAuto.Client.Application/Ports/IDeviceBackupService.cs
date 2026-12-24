namespace SkinAuto.Client.Application.Ports;

public interface IDeviceBackupService
{
    Task<byte[]> ExportAsync(string passphrase, CancellationToken cancellationToken = default);

    Task ImportAsync(byte[] backup, string passphrase, CancellationToken cancellationToken = default);
}