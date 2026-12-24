using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Integration.Tests.Steam;

public class SteamAuthenticatorTests : SteamTestBase
{
    [Test]
    public async Task PollLogin_WhenSessionExpired_ReturnsExpiredInsteadOfThrowing()
    {
        await Authenticator.BeginQrLoginAsync();
        Steam.PollEResult = "27";

        var poll = await Authenticator.PollLoginAsync();

        Assert.That(poll.Expired, Is.True);
        Assert.That(poll.Completed, Is.False);
        Assert.That(await Session.HasSessionAsync(), Is.False);
    }

    [Test]
    public async Task PollLogin_WhenSteamRejectsWithNonExpiredError_ReturnsExpiredAndClearsAttempt()
    {
        await Authenticator.BeginQrLoginAsync();
        Steam.PollEResult = "84"; // RateLimitExceeded — not Expired(27)

        var poll = await Authenticator.PollLoginAsync();

        Assert.That(poll.Expired, Is.True);
        Assert.That(poll.Completed, Is.False);
        Assert.ThrowsAsync<InvalidOperationException>(() => Authenticator.PollLoginAsync());
    }

    [Test]
    public async Task QrLink_FullFlow_PersistsSecretsAndLinks()
    {
        var challenge = await Authenticator.BeginQrLoginAsync();
        Assert.That(challenge.ChallengeUrl, Is.EqualTo(Steam.ChallengeUrl));

        Assert.That((await Authenticator.PollLoginAsync()).Completed, Is.False);
        Steam.LoginApproved = true;
        Assert.That((await Authenticator.PollLoginAsync()).Completed, Is.True);
        Assert.That(await Session.HasSessionAsync(), Is.True);
        Assert.That(await Session.GetSteamIdAsync(), Is.EqualTo(Steam.SteamId));

        var requirement = await Authenticator.AddAuthenticatorAsync();
        Assert.That(requirement.Channel, Is.EqualTo(SteamActivationChannel.Email));

        Assert.That(await Authenticator.FinalizeAsync("12345"), Is.True);

        Assert.That(await SecretAsync(SecretNames.SteamSharedSecret), Is.EqualTo(Convert.ToBase64String(Steam.SharedSecret)));
        Assert.That(await SecretAsync(SecretNames.SteamIdentitySecret), Is.EqualTo(Convert.ToBase64String(Steam.IdentitySecret)));
        Assert.That(await SecretAsync(SecretNames.SteamRevocationCode), Is.EqualTo(Steam.RevocationCode));
        Assert.That(await SecretAsync(SecretNames.SteamDeviceId), Does.StartWith("android:"));

        var status = await Authenticator.GetStatusAsync();
        Assert.That(status.Linked, Is.True);
        Assert.That(status.SteamId, Is.EqualTo(Steam.SteamId));
        Assert.That(status.BackupsAcknowledged, Is.False);
    }

    [Test]
    public async Task AddAuthenticator_WithPhoneOnAccount_RequiresSms()
    {
        Steam.PhoneHint = "12";
        await LinkLoginAsync();

        var requirement = await Authenticator.AddAuthenticatorAsync();

        Assert.That(requirement.Channel, Is.EqualTo(SteamActivationChannel.Sms));
        Assert.That(requirement.PhoneHint, Is.EqualTo("12"));
    }

    [Test]
    public async Task Finalize_WhenSteamWantsAnotherCode_ReturnsFalseAndDoesNotLink()
    {
        Steam.FinalizeSuccess = false;
        Steam.FinalizeWantMore = true;
        await LinkLoginAsync();
        await Authenticator.AddAuthenticatorAsync();

        Assert.That(await Authenticator.FinalizeAsync("12345"), Is.False);
        Assert.That((await Authenticator.GetStatusAsync()).Linked, Is.False);
        Assert.That(await SecretAsync(SecretNames.SteamSharedSecret), Is.Null);
    }

    [Test]
    public async Task Finalize_BadActivationCode_Throws()
    {
        Steam.FinalizeSuccess = false;
        Steam.FinalizeStatus = 89;
        await LinkLoginAsync();
        await Authenticator.AddAuthenticatorAsync();

        await Assert.ThatAsync(async () => await Authenticator.FinalizeAsync("00000"), Throws.InvalidOperationException);
    }

    [Test]
    public async Task AddAuthenticator_WhenAnotherAuthenticatorExists_Throws()
    {
        Steam.AddStatus = 2;
        await LinkLoginAsync();

        await Assert.ThatAsync(async () => await Authenticator.AddAuthenticatorAsync(), Throws.InvalidOperationException);
    }

    [Test]
    public async Task AddAuthenticator_WhenSteamReportsDuplicateRequest_ThrowsFriendlyError()
    {
        Steam.AddEResult = "29";
        await LinkLoginAsync();

        await Assert.ThatAsync(
            async () => await Authenticator.AddAuthenticatorAsync(),
            Throws.InvalidOperationException.With.Message.Contains("already has a mobile authenticator"));
    }

    [Test]
    public async Task AddAuthenticator_WhenAccountLockedDown_ThrowsFriendlyError()
    {
        Steam.AddEResult = "73";
        await LinkLoginAsync();

        await Assert.ThatAsync(
            async () => await Authenticator.AddAuthenticatorAsync(),
            Throws.InvalidOperationException.With.Message.Contains("verified phone number"));
    }

    [Test]
    public async Task AddAuthenticator_WhenSteamReturnsUnknownError_ThrowsFriendlyError()
    {
        Steam.AddEResult = "2";
        await LinkLoginAsync();

        await Assert.ThatAsync(
            async () => await Authenticator.AddAuthenticatorAsync(),
            Throws.InvalidOperationException.With.Message.Contains("error 2"));
    }

    [Test]
    public void CredentialsLogin_WithWrongPassword_ThrowsFriendlyError()
    {
        Steam.BeginCredentialsEResult = "5";

        Assert.That(
            async () => await Authenticator.BeginCredentialsLoginAsync("account", "wrong"),
            Throws.InvalidOperationException.With.Message.Contains("Incorrect account name or password"));
    }

    [Test]
    public async Task SubmitGuardCode_WithWrongCode_ThrowsFriendlyError()
    {
        Steam.Guards = [3];
        await Authenticator.BeginCredentialsLoginAsync("account", "password");
        Steam.SubmitGuardEResult = "88";

        await Assert.ThatAsync(
            async () => await Authenticator.SubmitGuardCodeAsync(SteamGuardChannel.DeviceCode, "00000"),
            Throws.InvalidOperationException.With.Message.Contains("incorrect"));
    }

    [Test]
    public async Task CredentialsLogin_ReturnsGuardChannels_ThenLinks()
    {
        Steam.Guards = [3]; // DeviceCode
        var challenge = await Authenticator.BeginCredentialsLoginAsync("account", "password");
        Assert.That(challenge.Guards, Does.Contain(SteamGuardChannel.DeviceCode));

        await Authenticator.SubmitGuardCodeAsync(SteamGuardChannel.DeviceCode, "ABCDE");
        Steam.LoginApproved = true;
        Assert.That((await Authenticator.PollLoginAsync()).Completed, Is.True);
        Assert.That(await Session.HasSessionAsync(), Is.True);
    }

    [Test]
    public async Task GetStatus_WhenConnected_ReturnsProfileNameAndAvatar()
    {
        Community.ProfileName = "CoolTrader";
        Community.AvatarUrl = "https://avatars.example/cool_full.jpg";
        await LinkLoginAsync();

        var status = await Authenticator.GetStatusAsync();

        Assert.That(status.Connected, Is.True);
        Assert.That(status.SteamId, Is.EqualTo(Steam.SteamId));
        Assert.That(status.ProfileName, Is.EqualTo("CoolTrader"));
        Assert.That(status.AvatarUrl, Is.EqualTo("https://avatars.example/cool_full.jpg"));
    }

    [Test]
    public async Task AcknowledgeBackups_SetsFlag()
    {
        await LinkFullyAsync();

        await Authenticator.AcknowledgeBackupsAsync();

        Assert.That((await Authenticator.GetStatusAsync()).BackupsAcknowledged, Is.True);
    }

    [Test]
    public async Task RevealRevocationCode_AfterLink_ReturnsStoredCode()
    {
        await LinkFullyAsync();

        Assert.That(await Authenticator.RevealRevocationCodeAsync(), Is.EqualTo(Steam.RevocationCode));
    }

    [Test]
    public async Task GenerateLoginCode_AfterLink_ReturnsSteamCode()
    {
        await LinkFullyAsync();

        var code = await Authenticator.GenerateLoginCodeAsync();

        Assert.That(code.Code, Does.Match("^[23456789BCDFGHJKMNPQRTVWXY]{5}$"));
        Assert.That(code.SecondsRemaining, Is.InRange(1, 30));
    }

    [Test]
    public async Task GenerateLoginCode_WhenNotLinked_Throws()
    {
        await Assert.ThatAsync(async () => await Authenticator.GenerateLoginCodeAsync(), Throws.InvalidOperationException);
    }

    [Test]
    public void CredentialsLogin_RejectedBySteam_Throws()
    {
        Steam.BeginClientId = 0;

        Assert.That(async () => await Authenticator.BeginCredentialsLoginAsync("account", "wrong"), Throws.InvalidOperationException);
    }

    [Test]
    public void SubmitGuardCode_WithoutCredentialsLogin_Throws()
    {
        Assert.That(async () => await Authenticator.SubmitGuardCodeAsync(SteamGuardChannel.EmailCode, "12345"), Throws.InvalidOperationException);
    }

    [Test]
    public void PollLogin_WithoutLogin_Throws()
    {
        Assert.That(async () => await Authenticator.PollLoginAsync(), Throws.InvalidOperationException);
    }

    [Test]
    public void AddAuthenticator_WithoutSession_Throws()
    {
        Assert.That(async () => await Authenticator.AddAuthenticatorAsync(), Throws.InvalidOperationException);
    }

    [Test]
    public async Task Unlink_WhenNotLinked_IsNoOp()
    {
        await Authenticator.UnlinkAsync();

        Assert.That(Steam.CallsTo("RemoveAuthenticator"), Is.EqualTo(0));
        Assert.That(await Session.HasSessionAsync(), Is.False);
    }

    [Test]
    public async Task RevealRevocationCode_DuringLinkBeforeFinalize_ReturnsPendingCode()
    {
        await LinkLoginAsync();
        await Authenticator.AddAuthenticatorAsync();

        Assert.That(await Authenticator.RevealRevocationCodeAsync(), Is.EqualTo(Steam.RevocationCode));
    }

    [Test]
    public async Task Unlink_RemovesAuthenticatorSecretsAndRow()
    {
        await LinkFullyAsync();

        await Authenticator.UnlinkAsync();

        Assert.That(Steam.CallsTo("RemoveAuthenticator"), Is.EqualTo(1));
        Assert.That(await Session.HasSessionAsync(), Is.False);
        Assert.That(await SecretAsync(SecretNames.SteamSharedSecret), Is.Null);
        Assert.That(await SecretAsync(SecretNames.SteamRevocationCode), Is.Null);
        Assert.That((await Authenticator.GetStatusAsync()).Linked, Is.False);
    }

    [Test]
    public async Task Unlink_WhenSteamRejectsRemoval_Throws()
    {
        await LinkFullyAsync();
        Steam.RemoveSuccess = false;

        await Assert.ThatAsync(async () => await Authenticator.UnlinkAsync(), Throws.InvalidOperationException);
    }

    // Runs QR begin → approve → poll, leaving a stored mobile session ready for AddAuthenticator.
    private async Task LinkLoginAsync()
    {
        await Authenticator.BeginQrLoginAsync();
        Steam.LoginApproved = true;
        await Authenticator.PollLoginAsync();
    }

    // Full link: login + add + finalize → fully linked authenticator.
    private async Task LinkFullyAsync()
    {
        await LinkLoginAsync();
        await Authenticator.AddAuthenticatorAsync();
        await Authenticator.FinalizeAsync("12345");
    }
}