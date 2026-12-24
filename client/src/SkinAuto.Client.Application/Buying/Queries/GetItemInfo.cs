using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Buying.Queries;

public sealed record ItemInfoView(decimal? Min, decimal? Max, decimal? Average, IReadOnlyList<ItemSaleView> Sales);

public sealed record ItemSaleView(DateTimeOffset At, decimal Price);

public sealed class GetItemInfoHandler(IOperatorRegistry operators)
{
    private const int RecentLimit = 12;

    public async Task<ItemInfoView?> HandleAsync(OperatorId @operator, ItemRef item, CancellationToken cancellationToken = default)
    {
        if (operators.Get(@operator) is not IOperatorQuotes quoting)
        {
            return null;
        }

        var info = await quoting.GetHistoryAsync(item, cancellationToken);
        if (info == null)
        {
            return null;
        }

        var sales = info.History
            .OrderByDescending(s => s.At)
            .Take(RecentLimit)
            .Select(s => new ItemSaleView(s.At, s.Price))
            .ToList();
        return new ItemInfoView(info.Min, info.Max, info.Average, sales);
    }
}