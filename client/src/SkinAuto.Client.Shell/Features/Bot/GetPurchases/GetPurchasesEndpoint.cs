using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Bot.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Bot.GetPurchases;

internal sealed class GetPurchasesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/bot/purchases", HandleAsync).WithTags("Bot");

    private static async Task<Ok<IReadOnlyList<PurchaseLogResponse>>> HandleAsync(GetPurchaseLogHandler handler, CancellationToken cancellationToken)
    {
        var logs = await handler.HandleAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<PurchaseLogResponse>>([.. logs.Select(PurchaseLogResponse.From)]);
    }
}