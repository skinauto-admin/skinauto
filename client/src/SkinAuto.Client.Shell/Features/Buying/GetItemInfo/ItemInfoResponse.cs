using SkinAuto.Client.Application.Buying.Queries;

namespace SkinAuto.Client.Shell.Features.Buying.GetItemInfo;

public sealed record ItemSaleResponse(DateTimeOffset At, decimal Price);

public sealed record ItemInfoResponse
{
    public decimal? Min { get; init; }

    public decimal? Max { get; init; }

    public decimal? Average { get; init; }

    public required IReadOnlyList<ItemSaleResponse> Sales { get; init; }

    public static ItemInfoResponse From(ItemInfoView view) => new()
    {
        Min = view.Min,
        Max = view.Max,
        Average = view.Average,
        Sales = [.. view.Sales.Select(s => new ItemSaleResponse(s.At, s.Price))],
    };
}