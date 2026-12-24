using SkinAuto.Client.Application.Ports;
using System.Globalization;

namespace SkinAuto.Client.Shell.Features.Steam;

public sealed record SteamStatusResponse(bool Connected, bool Linked, string? SteamId, string? ProfileName, string? AvatarUrl, bool BackupsAcknowledged)
{
    public static SteamStatusResponse From(SteamLinkStatus status) =>
        new(status.Connected, status.Linked, status.SteamId?.ToString(CultureInfo.InvariantCulture), status.ProfileName, status.AvatarUrl, status.BackupsAcknowledged);
}