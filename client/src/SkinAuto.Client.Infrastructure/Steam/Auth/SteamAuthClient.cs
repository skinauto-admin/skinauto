using Google.Protobuf;
using SkinAuto.Client.Infrastructure.Steam.Protos;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Steam.Auth;

internal enum SteamGuardType
{
    EmailCode = 2,
    DeviceCode = 3,
    DeviceConfirmation = 4,
    EmailConfirmation = 5,
}

internal sealed record SteamGuardOption(SteamGuardType Type, string Message);

internal sealed record BeginSession(ulong ClientId, byte[] RequestId, ulong SteamId, float Interval, IReadOnlyList<SteamGuardOption> Guards);

internal sealed record QrSession(ulong ClientId, byte[] RequestId, string ChallengeUrl, float Interval);

internal sealed record LoginPoll(string? RefreshToken, string? AccessToken, string? NewChallengeUrl);

internal sealed record AddAuthenticatorResult(int Status, string SharedSecret, string IdentitySecret, string DeviceId, string RevocationCode, string PhoneNumberHint);

internal sealed record FinalizeResult(bool Success, bool WantMore, int Status);

internal sealed class SteamAuthClient(HttpClient http)
{
    private const int PlatformMobileApp = 3;
    private const int PersistencePersistent = 1;

    public async Task<BeginSession> BeginCredentialsAsync(string account, string password, CancellationToken cancellationToken)
    {
        var key = await CallAsync<CAuthentication_GetPasswordRSAPublicKey_Response>(
            "IAuthenticationService", "GetPasswordRSAPublicKey",
            new CAuthentication_GetPasswordRSAPublicKey_Request { AccountName = account }, cancellationToken, get: true);

        var begin = await CallAsync<CAuthentication_BeginAuthSessionViaCredentials_Response>(
            "IAuthenticationService", "BeginAuthSessionViaCredentials",
            new CAuthentication_BeginAuthSessionViaCredentials_Request
            {
                AccountName = account,
                EncryptedPassword = EncryptPassword(password, key.PublickeyMod, key.PublickeyExp),
                EncryptionTimestamp = key.Timestamp,
                Persistence = (ESessionPersistence)PersistencePersistent,
                PlatformType = (EAuthTokenPlatformType)PlatformMobileApp,
                WebsiteId = "Mobile",
                DeviceFriendlyName = DeviceName,
                DeviceDetails = new CAuthentication_DeviceDetails
                {
                    DeviceFriendlyName = DeviceName,
                    PlatformType = (EAuthTokenPlatformType)PlatformMobileApp,
                },
            }, cancellationToken);

        if (begin.ClientId == 0)
            throw new InvalidOperationException($"Steam login failed: {begin.ExtendedErrorMessage}");

        var guards = begin.AllowedConfirmations
            .Select(c => new SteamGuardOption((SteamGuardType)(int)c.ConfirmationType, c.AssociatedMessage ?? string.Empty))
            .ToList();
        return new BeginSession(begin.ClientId, begin.RequestId.ToByteArray(), begin.Steamid, begin.Interval, guards);
    }

    public Task SubmitGuardCodeAsync(BeginSession session, SteamGuardType type, string code, CancellationToken cancellationToken) =>
        CallAsync<CAuthentication_UpdateAuthSessionWithSteamGuardCode_Response>(
            "IAuthenticationService", "UpdateAuthSessionWithSteamGuardCode",
            new CAuthentication_UpdateAuthSessionWithSteamGuardCode_Request
            {
                ClientId = session.ClientId,
                Steamid = session.SteamId,
                Code = code,
                CodeType = (EAuthSessionGuardType)(int)type,
            }, cancellationToken);

    public async Task<QrSession> BeginQrAsync(CancellationToken cancellationToken)
    {
        var begin = await CallAsync<CAuthentication_BeginAuthSessionViaQR_Response>(
            "IAuthenticationService", "BeginAuthSessionViaQR",
            new CAuthentication_BeginAuthSessionViaQR_Request
            {
                WebsiteId = "Mobile",
                PlatformType = (EAuthTokenPlatformType)PlatformMobileApp,
                DeviceFriendlyName = DeviceName,
                DeviceDetails = new CAuthentication_DeviceDetails
                {
                    DeviceFriendlyName = DeviceName,
                    PlatformType = (EAuthTokenPlatformType)PlatformMobileApp,
                },
            }, cancellationToken);
        return new QrSession(begin.ClientId, begin.RequestId.ToByteArray(), begin.ChallengeUrl, begin.Interval);
    }

    public async Task<LoginPoll> PollAsync(ulong clientId, byte[] requestId, CancellationToken cancellationToken)
    {
        var poll = await CallAsync<CAuthentication_PollAuthSessionStatus_Response>(
            "IAuthenticationService", "PollAuthSessionStatus",
            new CAuthentication_PollAuthSessionStatus_Request
            {
                ClientId = clientId,
                RequestId = ByteString.CopyFrom(requestId),
            }, cancellationToken);
        return new LoginPoll(
            string.IsNullOrEmpty(poll.RefreshToken) ? null : poll.RefreshToken,
            string.IsNullOrEmpty(poll.AccessToken) ? null : poll.AccessToken,
            string.IsNullOrEmpty(poll.NewChallengeUrl) ? null : poll.NewChallengeUrl);
    }

    public async Task<(string AccessToken, string? RotatedRefreshToken)> RenewAsync(ulong steamId, string refreshToken, bool rotate, CancellationToken cancellationToken)
    {
        var resp = await CallAsync<CAuthentication_AccessToken_GenerateForApp_Response>(
            "IAuthenticationService", "GenerateAccessTokenForApp",
            new CAuthentication_AccessToken_GenerateForApp_Request
            {
                RefreshToken = refreshToken,
                Steamid = steamId,
                RenewalType = (ETokenRenewalType)(rotate ? 1 : 0),
            }, cancellationToken);
        return (resp.AccessToken, string.IsNullOrEmpty(resp.RefreshToken) ? null : resp.RefreshToken);
    }

    public async Task<AddAuthenticatorResult> AddAuthenticatorAsync(ulong steamId, string accessToken, CancellationToken cancellationToken)
    {
        var deviceId = "android:" + Guid.NewGuid();
        var add = await CallAsync<CTwoFactor_AddAuthenticator_Response>(
            "ITwoFactorService", "AddAuthenticator",
            new CTwoFactor_AddAuthenticator_Request
            {
                Steamid = steamId,
                AuthenticatorType = 1,
                DeviceIdentifier = deviceId,
                Version = 1,
                AuthenticatorTime = (ulong)await QueryTimeAsync(cancellationToken),
            }, cancellationToken, accessToken: accessToken);

        return new AddAuthenticatorResult(
            add.Status,
            Convert.ToBase64String(add.SharedSecret.ToByteArray()),
            Convert.ToBase64String(add.IdentitySecret.ToByteArray()),
            deviceId,
            add.RevocationCode ?? string.Empty,
            add.PhoneNumberHint ?? string.Empty);
    }

    public async Task<FinalizeResult> FinalizeAsync(ulong steamId, string accessToken, string sharedSecret, string activationCode, long time, CancellationToken cancellationToken)
    {
        var fin = await CallAsync<CTwoFactor_FinalizeAddAuthenticator_Response>(
            "ITwoFactorService", "FinalizeAddAuthenticator",
            new CTwoFactor_FinalizeAddAuthenticator_Request
            {
                Steamid = steamId,
                AuthenticatorCode = SteamGuard.GenerateAuthCode(sharedSecret, time),
                AuthenticatorTime = (ulong)time,
                ActivationCode = activationCode,
            }, cancellationToken, accessToken: accessToken);
        return new FinalizeResult(fin.Success, fin.WantMore, fin.Status);
    }

    public async Task RemoveAsync(string accessToken, string revocationCode, CancellationToken cancellationToken)
    {
        var resp = await CallAsync<CTwoFactor_RemoveAuthenticator_Response>(
            "ITwoFactorService", "RemoveAuthenticator",
            new CTwoFactor_RemoveAuthenticator_Request
            {
                RevocationCode = revocationCode,
                RevocationReason = 1,
                SteamguardScheme = 1,
            }, cancellationToken, accessToken: accessToken);
        if (!resp.Success)
            throw new InvalidOperationException($"RemoveAuthenticator failed. Revocation attempts remaining: {resp.RevocationAttemptsRemaining}.");
    }

    public async Task<long> QueryTimeAsync(CancellationToken cancellationToken)
    {
        using var resp = await http.PostAsync("ITwoFactorService/QueryTime/v1/", new StringContent(string.Empty), cancellationToken);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cancellationToken));
        return long.Parse(doc.RootElement.GetProperty("response").GetProperty("server_time").GetString()!);
    }

    public static ulong SteamIdFromJwt(string jwt)
    {
        var parts = jwt.Split('.');
        var pad = parts[1].Replace('-', '+').Replace('_', '/').PadRight((parts[1].Length + 3) / 4 * 4, '=');
        using var doc = JsonDocument.Parse(Convert.FromBase64String(pad));
        return ulong.Parse(doc.RootElement.GetProperty("sub").GetString()!);
    }

    public static long ExpiryFromJwt(string jwt)
    {
        var parts = jwt.Split('.');
        var pad = parts[1].Replace('-', '+').Replace('_', '/').PadRight((parts[1].Length + 3) / 4 * 4, '=');
        using var doc = JsonDocument.Parse(Convert.FromBase64String(pad));
        return doc.RootElement.GetProperty("exp").GetInt64();
    }

    private const string DeviceName = "SkinAuto";

    private async Task<TResp> CallAsync<TResp>(string service, string method, IMessage request, CancellationToken cancellationToken, bool get = false, string? accessToken = null)
        where TResp : IMessage<TResp>, new()
    {
        using var req = BuildRequest(service, method, request, get, accessToken);
        using var resp = await http.SendAsync(req, cancellationToken);
        return await ReadProtoAsync<TResp>(resp, method, cancellationToken);
    }

    // Steam's ServiceMethod WebAPI tunnels protobuf over form-encoded HTTP: request is base64 in
    // `input_protobuf_encoded`, reply is raw protobuf bytes, result code is the `x-eresult` header
    // (not the HTTP status). BuildRequest/ReadProtoAsync are the only two places that know this.
    private static HttpRequestMessage BuildRequest(string service, string method, IMessage request, bool get, string? accessToken)
    {
        var payload = Convert.ToBase64String(request.ToByteArray());
        var url = $"{service}/{method}/v1/";
        if (accessToken is not null)
            url += $"?access_token={Uri.EscapeDataString(accessToken)}";
        if (!get)
        {
            return new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("input_protobuf_encoded", payload)]),
            };
        }

        var separator = accessToken is null ? '?' : '&';
        return new HttpRequestMessage(HttpMethod.Get, $"{url}{separator}input_protobuf_encoded={Uri.EscapeDataString(payload)}");
    }

    private static async Task<TResp> ReadProtoAsync<TResp>(HttpResponseMessage resp, string method, CancellationToken cancellationToken)
        where TResp : IMessage<TResp>, new()
    {
        var bytes = await resp.Content.ReadAsByteArrayAsync(cancellationToken);
        var eresult = Header(resp, "x-eresult");
        var errMsg = Header(resp, "x-error_message");

        if (eresult is not null and not "1")
            throw new SteamAuthException($"{method}: EResult={eresult} {errMsg}".Trim(), eresult);
        if (!resp.IsSuccessStatusCode)
            throw new SteamAuthException($"{method}: HTTP {(int)resp.StatusCode} {errMsg}".Trim(), eresult);

        try { return new MessageParser<TResp>(() => new TResp()).ParseFrom(bytes); }
        catch (Exception e) { throw new SteamAuthException($"{method}: unparseable response ({e.Message}).", eresult); }
    }

    private static string? Header(HttpResponseMessage r, string name) =>
        r.Headers.TryGetValues(name, out var v) ? v.FirstOrDefault() : null;

    private static string EncryptPassword(string password, string modHex, string expHex)
    {
        using var rsa = RSA.Create();
        rsa.ImportParameters(new RSAParameters
        {
            Modulus = Convert.FromHexString(modHex),
            Exponent = Convert.FromHexString(expHex),
        });
        // Steam's login server only accepts RSA/PKCS#1 v1.5-encrypted passwords; OAEP is rejected.
#pragma warning disable S5542 // padding is dictated by Steam's protocol, not our choice
        return Convert.ToBase64String(rsa.Encrypt(Encoding.UTF8.GetBytes(password), RSAEncryptionPadding.Pkcs1));
#pragma warning restore S5542
    }
}

public sealed class SteamAuthException(string message, string? eresult) : Exception(message)
{
    public string? EResult { get; } = eresult;
}