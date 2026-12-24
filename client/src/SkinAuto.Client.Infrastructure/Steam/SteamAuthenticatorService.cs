using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Refit;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Custody;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Infrastructure.Steam.Auth;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Steam;

internal sealed class SteamAuthenticatorService(
    IServiceScopeFactory scopeFactory,
    ISteamSessionManager session,
    IUiNotifier notifier,
    LinkedSteamAccounts linked,
    Guid profileId) : ISteamAuthenticator
{
    private const string SignInExpired = "Your Steam sign-in has expired. Sign in to Steam again, then import the .maFile.";
    private const int AddAuthenticatorOk = 1;
    private const int FinalizeBadSmsCode = 89;
    // EResult.Expired — the QR/auth session timed out; the attempt is dead and the caller must restart login.
    private const string ExpiredEResult = "27";
    // EResult.DuplicateRequest — Steam already has a mobile authenticator on the account, so a fresh add is rejected.
    private const string DuplicateRequestEResult = "29";
    // EResult.InvalidPassword — the account name or password is wrong.
    private const string InvalidPasswordEResult = "5";
    // EResult.RateLimitExceeded — too many sign-in attempts; Steam is temporarily throttling.
    private const string RateLimitEResult = "84";
    // EResult.TwoFactorCodeMismatch / EResult.InvalidLoginAuthCode — the submitted Steam Guard code is wrong.
    private const string TwoFactorMismatchEResult = "88";
    private const string InvalidLoginAuthCodeEResult = "65";
    // EResult.AccountLockedDown — Steam refuses to add an authenticator (account locked / needs a verified phone number).
    private const string AccountLockedDownEResult = "73";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private LoginAttempt? _login;
    private BeginSession? _credentialBegin;
    private PendingLink? _link;

    public async Task<ulong?> GetLinkedSteamIdAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        return await LoadAsync(scope, cancellationToken) is { Linked: true } row ? row.SteamId : null;
    }

    public async Task<SteamLinkStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var connected = await session.HasSessionAsync(cancellationToken);
        var row = await LoadAsync(scope, cancellationToken);
        var isLinked = row is { Linked: true };
        ulong? steamId = null;
        if (isLinked)
        {
            steamId = row!.SteamId;
        }
        else if (connected)
        {
            steamId = await session.GetSteamIdAsync(cancellationToken);
        }

        var profile = steamId is { } id
            ? await scope.ServiceProvider.GetRequiredService<SteamCommunityClient>().GetProfileAsync(id, cancellationToken)
            : new SteamProfileSummary(null, null);
        return new SteamLinkStatus(connected, isLinked, steamId, profile.Name, profile.AvatarUrl, isLinked && row!.BackupsAcknowledged);
    }

    public async Task<SteamLoginCode> GenerateLoginCodeAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var sharedSecret = await Secrets(scope).GetAsync(SecretNames.SteamSharedSecret, cancellationToken)
            ?? throw new InvalidOperationException("No Steam authenticator is linked.");
        var time = await scope.ServiceProvider.GetRequiredService<SteamAuthClient>().QueryTimeAsync(cancellationToken);
        var secondsRemaining = SteamGuard.CodePeriodSeconds - (int)(time % SteamGuard.CodePeriodSeconds);
        return new SteamLoginCode(SteamGuard.GenerateAuthCode(sharedSecret, time), secondsRemaining);
    }

    public async Task<SteamQrChallenge> BeginQrLoginAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var qr = await scope.ServiceProvider.GetRequiredService<SteamAuthClient>().BeginQrAsync(cancellationToken);
            _login = new LoginAttempt(qr.ClientId, qr.RequestId);
            _credentialBegin = null;
            return new SteamQrChallenge(qr.ChallengeUrl);
        }
        finally { _gate.Release(); }
    }

    public async Task<SteamCredentialChallenge> BeginCredentialsLoginAsync(string account, string password, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var begin = await scope.ServiceProvider.GetRequiredService<SteamAuthClient>().BeginCredentialsAsync(account, password, cancellationToken);
            _login = new LoginAttempt(begin.ClientId, begin.RequestId);
            _credentialBegin = begin;
            return new SteamCredentialChallenge([.. begin.Guards.Select(g => (SteamGuardChannel)(int)g.Type)]);
        }
        catch (SteamAuthException e) when (e.EResult == InvalidPasswordEResult)
        {
            throw new InvalidOperationException("Incorrect account name or password.");
        }
        catch (SteamAuthException e) when (e.EResult == RateLimitEResult)
        {
            throw new InvalidOperationException("Too many Steam sign-in attempts. Wait a few minutes and try again.");
        }
        finally { _gate.Release(); }
    }

    public async Task SubmitGuardCodeAsync(SteamGuardChannel channel, string code, CancellationToken cancellationToken = default)
    {
        var begin = _credentialBegin ?? throw new InvalidOperationException("No credentials login is in progress.");
        using var scope = scopeFactory.CreateScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<SteamAuthClient>()
                .SubmitGuardCodeAsync(begin, (SteamGuardType)(int)channel, code, cancellationToken);
        }
        catch (SteamAuthException e) when (e.EResult is TwoFactorMismatchEResult or InvalidLoginAuthCodeEResult)
        {
            throw new InvalidOperationException("That Steam Guard code is incorrect. Check the code and try again.");
        }
        catch (SteamAuthException e) when (e.EResult == DuplicateRequestEResult)
        {
            throw new InvalidOperationException("This code was already submitted. If sign-in didn't continue, request a fresh code and try again.");
        }
        catch (SteamAuthException e) when (e.EResult == ExpiredEResult)
        {
            _login = null;
            _credentialBegin = null;
            throw new InvalidOperationException("This login attempt expired. Start the Steam sign-in again.");
        }
    }

    public async Task<SteamLoginPoll> PollLoginAsync(CancellationToken cancellationToken = default)
    {
        var login = _login ?? throw new InvalidOperationException("No login is in progress.");
        using var scope = scopeFactory.CreateScope();
        LoginPoll poll;
        try
        {
            poll = await scope.ServiceProvider.GetRequiredService<SteamAuthClient>().PollAsync(login.ClientId, login.RequestId, cancellationToken);
        }
        catch (SteamAuthException)
        {
            // Any Steam rejection of the poll (expired, rate-limited, revoked attempt) means this attempt is dead.
            // Drop it and report expiry so the client stops polling and offers a restart instead of looping on a 500.
            _login = null;
            _credentialBegin = null;
            return new SteamLoginPoll(false, null, Expired: true);
        }

        if (poll.RefreshToken is null || poll.AccessToken is null)
        {
            return new SteamLoginPoll(false, poll.NewChallengeUrl);
        }

        var steamId = SteamAuthClient.SteamIdFromJwt(poll.RefreshToken);
        if (await linked.ProfileHoldingAsync(steamId, profileId, cancellationToken) is { } holder)
        {
            _login = null;
            _credentialBegin = null;
            return new SteamLoginPoll(
                false, null, Refused: $"This Steam account is already signed in on the \"{holder}\" profile.");
        }

        await session.StoreSessionAsync(steamId, poll.RefreshToken, poll.AccessToken, cancellationToken);
        _login = null;
        _credentialBegin = null;
        notifier.SteamStatusChanged();
        return new SteamLoginPoll(true, null);
    }

    public async Task<SteamActivationRequirement> AddAuthenticatorAsync(CancellationToken cancellationToken = default)
    {
        var accessToken = await session.GetAccessTokenAsync(cancellationToken)
            ?? throw new InvalidOperationException("No Steam mobile session — complete login first.");
        var steamId = await session.GetSteamIdAsync(cancellationToken)
            ?? throw new InvalidOperationException("No Steam mobile session — complete login first.");

        using var scope = scopeFactory.CreateScope();
        AddAuthenticatorResult add;
        try
        {
            add = await scope.ServiceProvider.GetRequiredService<SteamAuthClient>().AddAuthenticatorAsync(steamId, accessToken, cancellationToken);
        }
        catch (SteamAuthException e) when (e.EResult == DuplicateRequestEResult)
        {
            throw new InvalidOperationException(
                "This Steam account already has a mobile authenticator. If it's in SDA, go back and import its .maFile instead. Otherwise remove it in the Steam mobile app first, or if this app set it up, restore it from a device backup.");
        }
        catch (SteamAuthException e) when (e.EResult == AccountLockedDownEResult)
        {
            throw new InvalidOperationException(
                "Steam won't add an authenticator to this account. Add a verified phone number in the Steam mobile app first (the account may also be locked or restricted).");
        }
        catch (SteamAuthException e)
        {
            throw new InvalidOperationException(
                $"Steam couldn't add the authenticator (error {e.EResult}). Make sure the account has a verified phone number and no market/login restrictions, then try again.");
        }

        if (add.Status != AddAuthenticatorOk)
        {
            throw new InvalidOperationException(
                $"AddAuthenticator returned status {add.Status}. If an authenticator is still on your phone, remove it in the Steam app first, then retry. If it's in SDA, import its .maFile instead.");
        }

        _link = new PendingLink(steamId, add.SharedSecret, add.IdentitySecret, add.DeviceId, add.RevocationCode);
        return string.IsNullOrEmpty(add.PhoneNumberHint)
            ? new SteamActivationRequirement(SteamActivationChannel.Email, string.Empty)
            : new SteamActivationRequirement(SteamActivationChannel.Sms, add.PhoneNumberHint);
    }

    public async Task<bool> FinalizeAsync(string activationCode, CancellationToken cancellationToken = default)
    {
        var link = _link ?? throw new InvalidOperationException("Call AddAuthenticator before finalizing.");
        var accessToken = await session.GetAccessTokenAsync(cancellationToken)
            ?? throw new InvalidOperationException("Steam mobile session expired during linking.");

        using var scope = scopeFactory.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<SteamAuthClient>();
        var time = await client.QueryTimeAsync(cancellationToken);
        var fin = await client.FinalizeAsync(link.SteamId, accessToken, link.SharedSecret, activationCode, time, cancellationToken);

        if (fin.Status == FinalizeBadSmsCode)
            throw new InvalidOperationException("Invalid activation code.");
        if (fin.WantMore)
            return false;
        if (!fin.Success)
            throw new InvalidOperationException($"Finalize failed (status {fin.Status}).");

        await PersistLinkAsync(scope, link, cancellationToken);
        _link = null;
        notifier.SteamStatusChanged();
        return true;
    }

    public async Task ImportMaFileAsync(MaFileUpload upload, CancellationToken cancellationToken = default)
    {
        var accessToken = await session.GetAccessTokenAsync(cancellationToken)
            ?? throw new InvalidOperationException("Sign in to Steam first, then import the .maFile.");
        var steamId = await session.GetSteamIdAsync(cancellationToken)
            ?? throw new InvalidOperationException("Sign in to Steam first, then import the .maFile.");

        using var scope = scopeFactory.CreateScope();
        if (await LoadAsync(scope, cancellationToken) is { Linked: true })
        {
            throw new InvalidOperationException("This profile already has an authenticator. Unlink it before importing another.");
        }

        var file = MaFileReader.Read(upload);
        if (file.SteamId is { } fileSteamId && fileSteamId != steamId)
        {
            throw new InvalidOperationException(
                $"This .maFile is for Steam account {fileSteamId}, but you signed in as {steamId}. Choose that account's .maFile.");
        }

        var deviceId = file.DeviceId ?? MaFileReader.DeviceIdFor(steamId);
        var list = await ListAsync(scope, steamId, accessToken, file.IdentitySecret, deviceId, cancellationToken);
        if (list.NeedAuth)
        {
            // The cached access token can be revoked on Steam's side before it expires; mint a fresh one before blaming the file.
            session.Invalidate();
            accessToken = await session.GetAccessTokenAsync(cancellationToken) ?? throw new InvalidOperationException(SignInExpired);
            list = await ListAsync(scope, steamId, accessToken, file.IdentitySecret, deviceId, cancellationToken);
        }

        if (list.NeedAuth)
        {
            throw new InvalidOperationException(SignInExpired);
        }

        if (!list.Success)
        {
            throw new InvalidOperationException(
                "Steam didn't accept this .maFile's authenticator. If it was removed or replaced since, this file is out of date — use the one SDA is running with now.");
        }

        await PersistLinkAsync(scope, new PendingLink(steamId, file.SharedSecret, file.IdentitySecret, deviceId, file.RevocationCode), cancellationToken);
        _link = null;
        notifier.SteamStatusChanged();
    }

    // A signed confirmation list is the cheapest call that only succeeds for the account's live authenticator, so it
    // proves the identity secret before anything is stored - a stale one would otherwise fail silently at the first trade.
    private static async Task<ConfListResponse> ListAsync(
        IServiceScope scope, ulong steamId, string accessToken, string identitySecret, string deviceId, CancellationToken cancellationToken)
    {
        try
        {
            return await SteamConfirmations.ListAsync(
                scope.ServiceProvider.GetRequiredService<SteamCommunityClient>(), scope.ServiceProvider.GetRequiredService<SteamAuthClient>(),
                steamId, accessToken, identitySecret, deviceId, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or ApiException or ApiRequestException or JsonException
            || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new InvalidOperationException("Couldn't reach Steam to check this .maFile. Check your connection and try again.");
        }
    }

    public async Task<string> RevealRevocationCodeAsync(CancellationToken cancellationToken = default)
    {
        if (_link is { } pending)
        {
            return pending.RevocationCode;
        }

        using var scope = scopeFactory.CreateScope();
        return await Secrets(scope).GetAsync(SecretNames.SteamRevocationCode, cancellationToken)
            ?? throw new InvalidOperationException("No Steam authenticator is linked.");
    }

    public async Task AcknowledgeBackupsAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        var row = await LoadAsync(scope, cancellationToken) ?? throw new InvalidOperationException("No Steam authenticator is linked.");
        row.BackupsAcknowledged = true;
        await db.SaveChangesAsync(cancellationToken);
        notifier.SteamStatusChanged();
    }

    public async Task UnlinkAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var secrets = Secrets(scope);
        var revocationCode = await secrets.GetAsync(SecretNames.SteamRevocationCode, cancellationToken);
        var accessToken = await session.GetAccessTokenAsync(cancellationToken);
        if (revocationCode is not null && accessToken is not null)
        {
            await scope.ServiceProvider.GetRequiredService<SteamAuthClient>().RemoveAsync(accessToken, revocationCode, cancellationToken);
        }

        foreach (var name in SendingSecretNames)
        {
            await secrets.RemoveAsync(name, cancellationToken);
        }

        await session.ClearAsync(cancellationToken);

        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        var row = await LoadAsync(scope, cancellationToken);
        if (row is not null)
        {
            db.SteamAuthenticators.Remove(row);
            await db.SaveChangesAsync(cancellationToken);
        }

        _link = null;
        _login = null;
        _credentialBegin = null;
        notifier.SteamStatusChanged();
    }

    private static readonly string[] SendingSecretNames =
    [
        SecretNames.SteamSharedSecret,
        SecretNames.SteamIdentitySecret,
        SecretNames.SteamDeviceId,
        SecretNames.SteamRevocationCode,
    ];

    private static async Task PersistLinkAsync(IServiceScope scope, PendingLink link, CancellationToken cancellationToken)
    {
        var secrets = Secrets(scope);
        await secrets.SetAsync(SecretNames.SteamSharedSecret, link.SharedSecret, cancellationToken);
        await secrets.SetAsync(SecretNames.SteamIdentitySecret, link.IdentitySecret, cancellationToken);
        await secrets.SetAsync(SecretNames.SteamDeviceId, link.DeviceId, cancellationToken);
        await secrets.SetAsync(SecretNames.SteamRevocationCode, link.RevocationCode, cancellationToken);

        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        await SteamAuthenticatorRow.UpsertAsync(db, link.SteamId, backupsAcknowledged: false, cancellationToken);
    }

    private static Task<SteamAuthenticator?> LoadAsync(IServiceScope scope, CancellationToken cancellationToken) =>
        scope.ServiceProvider.GetRequiredService<ClientDbContext>().SteamAuthenticators.FirstOrDefaultAsync(cancellationToken);

    private static ISecretStore Secrets(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ISecretStore>();

    private sealed record LoginAttempt(ulong ClientId, byte[] RequestId);

    private sealed record PendingLink(ulong SteamId, string SharedSecret, string IdentitySecret, string DeviceId, string RevocationCode);
}