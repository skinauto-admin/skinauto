using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators;

// The last currency this venue reported, so a synchronous OperatorRules can name a floor that depends on it. Steam reads the
// same thing off its wallet; market.com only states its currency when a balance is read, and its own minimum is a fixed
// amount per currency - 0.5 on a rouble account, 0.005 on a dollar one - so clamping to a single constant was clamping a
// dollar account a hundredfold too high.
public sealed class VenueCurrencyState
{
    private Currency? last;

    public Currency? Last => last;

    public void Set(Currency currency) => last = currency;
}