using SkinAuto.Client.Application.Lists;

namespace SkinAuto.Client.Application.Buying.Commands;

public sealed class ExportBuyItemsHandler(IBuyItemStore store, TimeProvider clock)
{
    public async Task<byte[]> HandleAsync(CancellationToken cancellationToken = default) =>
        TradingListFile.Write(
            TradingListKind.Buying, [.. (await store.ListAsync(cancellationToken)).Select(BuyItemSnapshot.From)], clock.GetUtcNow());
}

// Replaces the whole list. Orders resting for items the file drops are cancelled by the coordinators' next pass, exactly as
// after "Clear all".
public sealed class ImportBuyItemsHandler(IBuyItemStore store, IOperatorRegistry operators)
{
    public async Task<int> HandleAsync(byte[] file, CancellationToken cancellationToken = default)
    {
        var items = TradingListFile.Read<BuyItemSnapshot>(TradingListKind.Buying, file)
            .Select((item, index) => TradingListFile.Build(operators, item.Operator, item.OperatorRef, index, item.Name, item.ToDomain))
            .ToList();
        await store.ReplaceAllAsync(items, cancellationToken);
        return items.Count;
    }
}