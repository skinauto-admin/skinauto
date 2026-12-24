namespace SkinAuto.Client.Shell.Features.Steam.BeginSteamCredentialsLogin;

public sealed record CredentialChallengeResponse(IReadOnlyList<int> Guards);