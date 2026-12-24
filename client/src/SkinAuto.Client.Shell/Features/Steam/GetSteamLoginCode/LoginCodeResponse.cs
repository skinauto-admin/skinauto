namespace SkinAuto.Client.Shell.Features.Steam.GetSteamLoginCode;

public sealed record LoginCodeResponse(string Code, int SecondsRemaining);