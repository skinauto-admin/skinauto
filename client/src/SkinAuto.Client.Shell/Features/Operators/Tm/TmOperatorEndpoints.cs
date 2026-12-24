using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Operators.Commands;
using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Application.Settings.Commands;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Operators.Tm;

// market.csgo's own endpoints. Per venue rather than one generic pair, because what a venue configures is exactly what
// differs between venues: Steam's trading half will want reprice hysteresis and a watch-list cycle, and a shared
// request body would have to grow every field any venue ever wants and mean nothing on the others.
internal sealed class TmOperatorEndpoints : IEndpoint
{
    private const OperatorId Venue = OperatorId.Tm;

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var tm = app.MapGroup("/api/operators/tm").WithTags("Operators");
        tm.MapGet("", GetAsync);
        tm.MapPut("", UpdateAsync);
        tm.MapPut("credentials", SetApiKeyAsync);
    }

    private static async Task<Ok<OperatorResponse>> GetAsync(
        GetOperatorHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(OperatorResponse.From(await handler.HandleAsync(Venue, cancellationToken)));

    private static async Task<Ok<OperatorResponse>> UpdateAsync(
        TmSettingsRequest request, UpdateOperatorSettingsHandler handler, CancellationToken cancellationToken)
    {
        var view = await handler.HandleAsync(
            new UpdateOperatorSettingsCommand(Venue, request.PollIntervalSeconds, request.LiveFeedEnabled, request.Enabled),
            cancellationToken);

        return TypedResults.Ok(OperatorResponse.From(view));
    }

    // Write-only: the key is validated against the venue, stored, and never read back out.
    private static async Task<Ok<OperatorResponse>> SetApiKeyAsync(
        TmCredentialsRequest request,
        SetApiKeyHandler credentials,
        GetOperatorHandler handler,
        CancellationToken cancellationToken)
    {
        await credentials.HandleAsync(new SetApiKeyCommand(Venue, request.ApiKey), cancellationToken);
        return TypedResults.Ok(OperatorResponse.From(await handler.HandleAsync(Venue, cancellationToken)));
    }
}

public sealed record TmSettingsRequest
{
    public required int PollIntervalSeconds { get; init; }

    public required bool LiveFeedEnabled { get; init; }

    public required bool Enabled { get; init; }
}

public sealed record TmCredentialsRequest
{
    public required string ApiKey { get; init; }
}