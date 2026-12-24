namespace SkinAuto.Client.Shell.Features.Steam.ImportSteamMaFile;

public sealed record ImportMaFileRequest(string MaFile, string? Manifest, string? Passphrase, string? FileName);