using System.Security.Cryptography;

namespace SkinAuto.Client.Shell.Configuration;

public sealed class SharedSecret
{
    public string Value { get; } =
        Environment.GetEnvironmentVariable("SKINAUTO_LOCAL_SECRET") is { Length: > 0 } fixedSecret
            ? fixedSecret
            : Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}