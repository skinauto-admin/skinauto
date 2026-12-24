using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Steam;

namespace SkinAuto.Client.Infrastructure.Persistence;

// Also the consent store, because consent is a column on this venue's own row: a second store would mean two writers
// to one row and a second place to remember to clear on an account switch.
internal sealed class SteamMarketConfigStore(ClientDbContext db) : IOperatorConfigStore, ISteamTradingConsent
{
    public OperatorId Operator => OperatorId.Steam;

    public async Task<OperatorConfig?> FindAsync(CancellationToken cancellationToken = default) =>
        (await RowAsync(cancellationToken))?.ToDomain();

    public async Task SaveAsync(OperatorConfig config, CancellationToken cancellationToken = default)
    {
        (await AddedRowAsync(cancellationToken)).CopyFrom(config);
        await db.SaveChangesAsync(cancellationToken);
    }

    // Defaulted rather than nullable: a venue with no settings row yet still has to reprice sanely, and the entity's own
    // default is the one place that number is stated.
    public async Task<decimal> RepriceHysteresisPercentAsync(CancellationToken cancellationToken = default) =>
        (await RowAsync(cancellationToken))?.RepriceHysteresisPercent ?? new SteamMarketConfig().RepriceHysteresisPercent;

    public async Task<DateTimeOffset?> AcceptedAtAsync(CancellationToken cancellationToken = default) =>
        (await RowAsync(cancellationToken))?.ConsentAcceptedAt;

    // Idempotent: re-accepting keeps the original date, which is the one the user actually agreed on.
    public Task AcceptAsync(CancellationToken cancellationToken = default) => RestoreAsync(DateTimeOffset.UtcNow, cancellationToken);

    public async Task RestoreAsync(DateTimeOffset acceptedAt, CancellationToken cancellationToken = default)
    {
        var row = await AddedRowAsync(cancellationToken);
        row.ConsentAcceptedAt ??= acceptedAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    // FirstOrDefault, not FindAsync: the account query filter does not apply to FindAsync.
    private Task<SteamMarketConfig?> RowAsync(CancellationToken cancellationToken) =>
        db.SteamMarketConfig.FirstOrDefaultAsync(cancellationToken);

    private async Task<SteamMarketConfig> AddedRowAsync(CancellationToken cancellationToken)
    {
        if (await RowAsync(cancellationToken) is { } existing)
        {
            return existing;
        }

        var row = new SteamMarketConfig();
        db.SteamMarketConfig.Add(row);
        return row;
    }
}