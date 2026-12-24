using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Infrastructure.Persistence;

internal sealed class TmConfigStore(ClientDbContext db) : IOperatorConfigStore
{
    public OperatorId Operator => OperatorId.Tm;

    public async Task<OperatorConfig?> FindAsync(CancellationToken cancellationToken = default) =>
        (await db.TmConfig.FirstOrDefaultAsync(cancellationToken))?.ToDomain();

    public async Task SaveAsync(OperatorConfig config, CancellationToken cancellationToken = default)
    {
        var row = await db.TmConfig.FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            row = new TmConfig();
            db.TmConfig.Add(row);
        }

        row.CopyFrom(config);
        await db.SaveChangesAsync(cancellationToken);
    }
}