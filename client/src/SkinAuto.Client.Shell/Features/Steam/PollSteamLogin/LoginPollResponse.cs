namespace SkinAuto.Client.Shell.Features.Steam.PollSteamLogin;

public sealed record LoginPollResponse(bool Completed, string? NewChallengeUrl, bool Expired, string? Refused);