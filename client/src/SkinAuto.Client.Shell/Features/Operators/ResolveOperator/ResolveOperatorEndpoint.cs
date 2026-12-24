using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Operators.ResolveOperator;

internal sealed class ResolveOperatorEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/operators/resolve", HandleAsync).WithTags("Operators");

    // 204 for a link no venue claims: the dialog shows its own "couldn't read that link" copy, and a pasted URL being
    // wrong is not a server error.
    private static async Task<Results<Ok<ResolvedItemResponse>, NoContent>> HandleAsync(
        string link,
        ResolveOperatorHandler handler,
        CancellationToken cancellationToken)
    {
        var view = await handler.HandleAsync(link, cancellationToken);
        return view is null ? TypedResults.NoContent() : TypedResults.Ok(ResolvedItemResponse.From(view));
    }
}