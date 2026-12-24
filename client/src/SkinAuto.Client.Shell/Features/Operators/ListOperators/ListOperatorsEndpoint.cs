using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Operators.ListOperators;

internal sealed class ListOperatorsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/operators", HandleAsync).WithTags("Operators");

    private static async Task<Ok<IReadOnlyList<OperatorResponse>>> HandleAsync(
        ListOperatorsHandler handler,
        CancellationToken cancellationToken)
    {
        var views = await handler.HandleAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<OperatorResponse>>([.. views.Select(OperatorResponse.From)]);
    }
}