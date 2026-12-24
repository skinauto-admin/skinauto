using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Selling.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Selling.GetInventory;

// Ref is the venue's own opaque routing tag, handed back verbatim when the user turns a group into a sell rule.
public sealed record InventoryGroupResponse(
    [property: OperatorName] string Operator, string? Ref, string? Group, string MarketHashName, int Count, int Locked, string? ImageUrl, string? MarketUrl);

internal sealed class GetInventoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/selling/inventory", HandleAsync).WithTags("Selling");

    private static async Task<Ok<IReadOnlyList<InventoryGroupResponse>>> HandleAsync(
        GetInventoryHandler handler,
        string? @operator,
        bool refresh = false,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        // operator narrows the read to one venue (a picker only ever shows one); refresh asks a caching venue
        // (market.com) to re-read from Steam first, throttled in the handler so repeated opens stay cheap; force is the
        // user pressing refresh, and skips that throttle because they are asking for fresh data on purpose.
        var items = await handler.HandleAsync(
            @operator is null ? null : OperatorIds.Parse(@operator), refresh, force, cancellationToken);
        return TypedResults.Ok<IReadOnlyList<InventoryGroupResponse>>(
            [.. items.Select(i => new InventoryGroupResponse(
                OperatorIds.Name(i.Operator), i.OperatorRef, i.Presentation?.Group, i.MarketHashName, i.Count, i.Locked, i.Presentation?.ImageUrl, i.Presentation?.MarketUrl))]);
    }
}