namespace SkinAuto.Client.Application.Ports.Operators;

public interface IOperatorAccount
{
    Task<OperatorBalance> GetBalanceAsync(CancellationToken cancellationToken = default);

    // Checks a credential before it is stored and reports which Steam account it belongs to, so a key from another
    // account is rejected instead of silently trading on the wrong one. Takes the credential explicitly because it is
    // not in the secret store yet. Null means the venue rejected it.
    Task<ulong?> ResolveOwnerSteamIdAsync(string credential, CancellationToken cancellationToken = default);
}

// The venue's raw currency code. An unrecognised one must become a ReadinessProblem, never a default: mislabelling
// a GBP wallet as USD makes every price in the UI wrong by the FX rate, invisibly.
public sealed record OperatorBalance(decimal Amount, string CurrencyCode);