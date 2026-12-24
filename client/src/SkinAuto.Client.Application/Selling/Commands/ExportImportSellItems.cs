using SkinAuto.Client.Application.Lists;

namespace SkinAuto.Client.Application.Selling.Commands;

public sealed class ExportSellItemsHandler(ISellItemStore store, TimeProvider clock)
{
    public async Task<byte[]> HandleAsync(CancellationToken cancellationToken = default) =>
        TradingListFile.Write(
            TradingListKind.Selling, [.. (await store.ListAsync(cancellationToken)).Select(SellItemSnapshot.From)], clock.GetUtcNow());
}

// Replaces the whole list; listings for items the file drops are pulled by the coordinators' next pass, as after "Clear all".
public sealed class ImportSellItemsHandler(ISellItemStore store, IOperatorRegistry operators)
{
    public async Task<int> HandleAsync(byte[] file, CancellationToken cancellationToken = default)
    {
        var items = TradingListFile.Read<SellItemSnapshot>(TradingListKind.Selling, file)
            .Select((item, index) => TradingListFile.Build(operators, item.Operator, item.OperatorRef, index, item.Name, item.ToDomain))
            .ToList();
        // One listing per item, as adding by hand enforces; the database would otherwise refuse the second with no reason given.
        if (items.Select((item, index) => (item, index)).GroupBy(x => x.item.ToKey()).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            var (item, index) = twice.ElementAt(1);
            throw TradingListFile.Refused(index, item.Name, "it's already earlier in the file.");
        }

        await store.ReplaceAllAsync(items, cancellationToken);
        return items.Count;
    }
}