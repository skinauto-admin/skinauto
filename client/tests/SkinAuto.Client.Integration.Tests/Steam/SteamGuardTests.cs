using SkinAuto.Client.Infrastructure.Steam;

namespace SkinAuto.Client.Integration.Tests.Steam;

// SteamGuard is the confirmation/TOTP crux. Vectors below were computed
// independently (raw HMACSHA1) — not echoed from the implementation.
public class SteamGuardTests
{
    private const string Secret = "MTIzNDU2Nzg5MDEyMzQ1Njc4OTA="; // ascii "12345678901234567890"

    [Test]
    public void GenerateAuthCode_KnownVector_Matches()
    {
        Assert.That(SteamGuard.GenerateAuthCode(Secret, 1600000000), Is.EqualTo("J8D72"));
    }

    [Test]
    public void GenerateConfirmationHash_KnownVector_Matches()
    {
        Assert.That(SteamGuard.GenerateConfirmationHash(Secret, 1600000000, "list"), Is.EqualTo("J3vIV8SwSBtl/8AUWV9e0vaRO2Y="));
    }

    [Test]
    public void GenerateAuthCode_IsDeterministic_AndUsesSteamAlphabet()
    {
        var code = SteamGuard.GenerateAuthCode(Secret, 1712345678);

        Assert.That(code, Is.EqualTo(SteamGuard.GenerateAuthCode(Secret, 1712345678)));
        Assert.That(code, Has.Length.EqualTo(5));
        Assert.That(code, Does.Match("^[23456789BCDFGHJKMNPQRTVWXY]{5}$"));
    }

    [Test]
    public void GenerateAuthCode_ChangesAcrossThirtySecondWindows()
    {
        Assert.That(SteamGuard.GenerateAuthCode(Secret, 1600000000), Is.EqualTo(SteamGuard.GenerateAuthCode(Secret, 1600000019)));
        Assert.That(SteamGuard.GenerateAuthCode(Secret, 1600000000), Is.Not.EqualTo(SteamGuard.GenerateAuthCode(Secret, 1600000020)));
    }

    [Test]
    public void GenerateConfirmationHash_DiffersByTag()
    {
        Assert.That(
            SteamGuard.GenerateConfirmationHash(Secret, 1600000000, "list"),
            Is.Not.EqualTo(SteamGuard.GenerateConfirmationHash(Secret, 1600000000, "allow")));
    }
}