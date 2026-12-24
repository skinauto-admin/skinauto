using Google.Protobuf;
using SkinAuto.Client.Infrastructure.Steam.Protos;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace SkinAuto.Client.Integration.Tests.Steam;

// Stubs api.steampowered.com's IAuthenticationService / ITwoFactorService for SteamAuthClient: protobuf bodies
// with an x-eresult header, plus the JSON QueryTime endpoint. Dispatches on the URL's method segment.
public sealed class FakeSteamApiHandler : HttpMessageHandler
{
    private readonly RSA _rsa = RSA.Create(2048);

    public ulong SteamId { get; set; } = 76561198000000104UL;

    public bool LoginApproved { get; set; }

    // x-eresult for PollAuthSessionStatus; "27" = Expired (dead QR/auth session).
    public string PollEResult { get; set; } = "1";

    public string ChallengeUrl { get; set; } = "https://s.team/q/1/12345";

    public byte[] SharedSecret { get; set; } = [1, 2, 3, 4, 5];

    public byte[] IdentitySecret { get; set; } = [6, 7, 8, 9, 10];

    public string RevocationCode { get; set; } = "R12345";

    public string PhoneHint { get; set; } = string.Empty;

    public int AddStatus { get; set; } = 1;

    // x-eresult for AddAuthenticator; "29" = DuplicateRequest (an authenticator already exists on the account).
    public string AddEResult { get; set; } = "1";

    public bool FinalizeSuccess { get; set; } = true;

    public bool FinalizeWantMore { get; set; }

    public int FinalizeStatus { get; set; } = 1;

    public bool RemoveSuccess { get; set; } = true;

    public string RenewEResult { get; set; } = "1";

    // When set, GenerateAccessTokenForApp also returns a rotated refresh_token (the ~200-day rollover path).
    public bool RenewRotatesRefresh { get; set; }

    // client_id returned by BeginAuthSessionViaCredentials; 0 signals a rejected login.
    public ulong BeginClientId { get; set; } = 1;

    // x-eresult for BeginAuthSessionViaCredentials; "5" = InvalidPassword, "84" = RateLimitExceeded.
    public string BeginCredentialsEResult { get; set; } = "1";

    // x-eresult for UpdateAuthSessionWithSteamGuardCode; "88" = TwoFactorCodeMismatch, "29" = DuplicateRequest.
    public string SubmitGuardEResult { get; set; } = "1";

    public long ServerTime { get; set; } = 1600000000;

    public IReadOnlyList<int> Guards { get; set; } = [2]; // EmailCode

    // IEconService/GetTradeOffer's offer object; null answers as Steam does for an offer it does not know - no offer at all.
    public object? TradeOffer { get; set; }

    private readonly Dictionary<string, int> _calls = [];

    public int CallsTo(string method) => _calls.GetValueOrDefault(method);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var parts = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
        var method = parts[1];
        _calls[method] = _calls.GetValueOrDefault(method) + 1;

        return Task.FromResult(method switch
        {
            "GetTradeOffer" => Json(System.Text.Json.JsonSerializer.Serialize(new { response = TradeOffer is null ? new { } : (object)new { offer = TradeOffer } })),
            "QueryTime" => Json("{\"response\":{\"server_time\":\"" + ServerTime + "\"}}"),
            "GetPasswordRSAPublicKey" => Proto(RsaKey()),
            "BeginAuthSessionViaCredentials" => Proto(BeginCredentials(), BeginCredentialsEResult),
            "UpdateAuthSessionWithSteamGuardCode" => Proto(new CAuthentication_UpdateAuthSessionWithSteamGuardCode_Response(), SubmitGuardEResult),
            "BeginAuthSessionViaQR" => Proto(BeginQr()),
            "PollAuthSessionStatus" => Proto(Poll(), PollEResult),
            "GenerateAccessTokenForApp" => Proto(Renew(), RenewEResult),
            "AddAuthenticator" => Proto(Add(), AddEResult),
            "FinalizeAddAuthenticator" => Proto(new CTwoFactor_FinalizeAddAuthenticator_Response { Success = FinalizeSuccess, WantMore = FinalizeWantMore, Status = FinalizeStatus }),
            "RemoveAuthenticator" => Proto(new CTwoFactor_RemoveAuthenticator_Response { Success = RemoveSuccess, RevocationAttemptsRemaining = 3 }),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
    }

    private CAuthentication_GetPasswordRSAPublicKey_Response RsaKey()
    {
        var p = _rsa.ExportParameters(false);
        return new CAuthentication_GetPasswordRSAPublicKey_Response
        {
            PublickeyMod = Convert.ToHexString(p.Modulus!),
            PublickeyExp = Convert.ToHexString(p.Exponent!),
            Timestamp = 1UL,
        };
    }

    private CAuthentication_BeginAuthSessionViaCredentials_Response BeginCredentials()
    {
        var resp = new CAuthentication_BeginAuthSessionViaCredentials_Response
        {
            ClientId = BeginClientId,
            RequestId = ByteString.CopyFromUtf8("req"),
            Steamid = SteamId,
            Interval = 1,
            ExtendedErrorMessage = "bad password",
        };
        foreach (var g in Guards)
        {
            resp.AllowedConfirmations.Add(new CAuthentication_AllowedConfirmation { ConfirmationType = (EAuthSessionGuardType)g });
        }
        return resp;
    }

    private CAuthentication_BeginAuthSessionViaQR_Response BeginQr() => new()
    {
        ClientId = 1,
        RequestId = ByteString.CopyFromUtf8("req"),
        ChallengeUrl = ChallengeUrl,
        Interval = 1,
    };

    private CAuthentication_PollAuthSessionStatus_Response Poll() =>
        LoginApproved
            ? new CAuthentication_PollAuthSessionStatus_Response { RefreshToken = Jwt(), AccessToken = Jwt() }
            : new CAuthentication_PollAuthSessionStatus_Response();

    private CAuthentication_AccessToken_GenerateForApp_Response Renew() =>
        new() { AccessToken = Jwt(), RefreshToken = RenewRotatesRefresh ? Jwt() : string.Empty };

    private CTwoFactor_AddAuthenticator_Response Add() => new()
    {
        Status = AddStatus,
        SharedSecret = ByteString.CopyFrom(SharedSecret),
        IdentitySecret = ByteString.CopyFrom(IdentitySecret),
        RevocationCode = RevocationCode,
        PhoneNumberHint = PhoneHint,
    };

    private string Jwt() => MakeJwt(SteamId);

    // A MobileApp-style JWT carrying sub (steamid) + a future exp — all SteamAuthClient decodes from it.
    public static string MakeJwt(ulong steamId, long? expUnixSeconds = null)
    {
        var exp = expUnixSeconds ?? DateTimeOffset.UtcNow.AddHours(24).ToUnixTimeSeconds();
        return $"{B64Url("{\"alg\":\"none\"}")}.{B64Url($"{{\"sub\":\"{steamId}\",\"exp\":{exp}}}")}.sig";
    }

    private static string B64Url(string s) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static HttpResponseMessage Proto(IMessage message, string eresult = "1")
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(message.ToByteArray()),
        };
        response.Headers.TryAddWithoutValidation("x-eresult", eresult);
        return response;
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _rsa.Dispose();
        }

        base.Dispose(disposing);
    }
}