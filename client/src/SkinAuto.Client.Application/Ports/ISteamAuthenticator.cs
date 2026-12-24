namespace SkinAuto.Client.Application.Ports;

public sealed record SteamLinkStatus(bool Connected, bool Linked, ulong? SteamId, string? ProfileName, string? AvatarUrl, bool BackupsAcknowledged);

public enum SteamActivationChannel { Email, Sms }

public sealed record SteamActivationRequirement(SteamActivationChannel Channel, string PhoneHint);

public enum SteamGuardChannel { EmailCode = 2, DeviceCode = 3, DeviceConfirmation = 4, EmailConfirmation = 5 }

public sealed record SteamCredentialChallenge(IReadOnlyList<SteamGuardChannel> Guards);

public sealed record SteamQrChallenge(string ChallengeUrl);

public sealed record SteamLoginPoll(bool Completed, string? NewChallengeUrl, bool Expired = false, string? Refused = null);

public sealed record SteamLoginCode(string Code, int SecondsRemaining);

// An SDA .maFile as the user picked it. Manifest and passphrase come only with an SDA folder that has encryption on.
public sealed record MaFileUpload(string MaFile, string? Manifest, string? Passphrase, string? FileName = null);

public interface ISteamAuthenticator
{
    Task<SteamLinkStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    // The linked account's public SteamID, read straight from local storage: the session heartbeat needs it on every
    // tick and must not wait on Steam to get it.
    Task<ulong?> GetLinkedSteamIdAsync(CancellationToken cancellationToken = default);

    Task<SteamLoginCode> GenerateLoginCodeAsync(CancellationToken cancellationToken = default);

    // Remove the authenticator via the stored revocation code, reverting the account to email Steam Guard.
    Task UnlinkAsync(CancellationToken cancellationToken = default);

    // --- Login (acquire a MobileApp session) — QR-preferred, credentials fallback ---
    Task<SteamQrChallenge> BeginQrLoginAsync(CancellationToken cancellationToken = default);

    Task<SteamCredentialChallenge> BeginCredentialsLoginAsync(string account, string password, CancellationToken cancellationToken = default);

    Task SubmitGuardCodeAsync(SteamGuardChannel channel, string code, CancellationToken cancellationToken = default);

    Task<SteamLoginPoll> PollLoginAsync(CancellationToken cancellationToken = default);

    Task<SteamActivationRequirement> AddAuthenticatorAsync(CancellationToken cancellationToken = default);

    // Enter the activation code Steam delivered. Returns false when Steam asks for another code (retry next
    // 30s TOTP window); true when the authenticator is finalized.
    Task<bool> FinalizeAsync(string activationCode, CancellationToken cancellationToken = default);

    // Adopt the authenticator an SDA .maFile already holds instead of adding a new one, so Steam starts no
    // trade hold. Needs the signed-in session; ends linked exactly as FinalizeAsync does, backup gate still pending.
    Task ImportMaFileAsync(MaFileUpload upload, CancellationToken cancellationToken = default);

    Task<string> RevealRevocationCodeAsync(CancellationToken cancellationToken = default);

    Task AcknowledgeBackupsAsync(CancellationToken cancellationToken = default);
}