using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

// Per venue, because there is no account-wide currency to detect: a TM account may be in EUR while the same user's
// Steam wallet is in UAH, and nothing is ever converted between them.
public sealed class AccountCurrencySync(
    IOperatorRegistry operators, OperatorConfigs configs, AccountCurrencyCache cache, ILogger<AccountCurrencySync> logger)
{
    public async Task<Currency?> EnsureAsync(IOperator @operator, CancellationToken cancellationToken = default)
    {
        if (cache.Get(@operator.Id) is { } cached)
        {
            return cached;
        }

        if (@operator is not IOperatorAccount account)
        {
            return null;
        }

        // A venue the user has switched off is not asked what currency it is in. The reads are not free - Steam's
        // wallet comes off a rate-limited page - and a paused venue prices nothing, so there is nothing to detect for.
        if (!(await configs.ForAsync(@operator, cancellationToken)).Enabled)
        {
            return null;
        }

        try
        {
            var balance = await account.GetBalanceAsync(cancellationToken);
            var currency = Currency.FromCode(balance.CurrencyCode);
            var config = await configs.ForAsync(@operator, cancellationToken);
            config.DetectCurrency(currency);
            await configs.SaveAsync(config, cancellationToken);
            cache.Set(@operator.Id, currency);
            logger.CurrencyDetected(@operator.Id, currency);
            return currency;
        }
        // The stored currency is deliberately not reused as a fallback: it may be exactly what went stale, and
        // pricing against a stale currency spends real money.
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.DetectionFailed(@operator.Id, e);
            return null;
        }
    }

    public async Task EnsureAllAsync(CancellationToken cancellationToken = default)
    {
        foreach (var op in operators.All)
        {
            await EnsureAsync(op, cancellationToken);
        }
    }

    public void ClearCache() => cache.Clear();
}