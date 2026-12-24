using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Operators.ResolveOperator;

public sealed record ResolvedItemResponse
{
    [OperatorName]
    public required string Operator { get; init; }

    [OperatorStatusName]
    public required string Status { get; init; }

    public required string MarketHashName { get; init; }

    public string? Variant { get; init; }

    public string? OperatorRef { get; init; }

    public string? Group { get; init; }

    public string? ImageUrl { get; init; }

    public required string MarketUrl { get; init; }

    public static ResolvedItemResponse From(ResolvedItemView view) => new()
    {
        Operator = view.Operator.ToString().ToLowerInvariant(),
        Status = OperatorResponse.StatusName(view.Status),
        MarketHashName = view.MarketHashName,
        Variant = view.Variant,
        OperatorRef = view.OperatorRef,
        Group = view.Group,
        ImageUrl = view.ImageUrl,
        MarketUrl = view.MarketUrl,
    };
}