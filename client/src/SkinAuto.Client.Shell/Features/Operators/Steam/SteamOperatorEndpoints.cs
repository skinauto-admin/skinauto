using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Operators.Commands;
using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Operators.Steam;

// The Steam Community Market as a venue, which is not the same thing as the Steam account under /api/steam: that one is
// custody and is required, this one is optional and undocumented. Hence a consent sub-resource where market.csgo has a
// credentials one - the acknowledgement is what standing this venue up costs.
internal sealed class SteamOperatorEndpoints : IEndpoint
{
    private const OperatorId Venue = OperatorId.Steam;

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var steam = app.MapGroup("/api/operators/steam").WithTags("Operators");
        steam.MapGet("", GetAsync);
        steam.MapPut("", UpdateAsync);
        steam.MapPut("consent", AcceptTermsAsync);
    }

    private static async Task<Ok<SteamOperatorResponse>> GetAsync(
        GetOperatorHandler handler, ISteamTradingConsent consent, CancellationToken cancellationToken) =>
        TypedResults.Ok(await SteamOperatorResponse.FromAsync(
            await handler.HandleAsync(Venue, cancellationToken), consent, cancellationToken));

    private static async Task<Ok<SteamOperatorResponse>> UpdateAsync(
        SteamSettingsRequest request,
        UpdateSteamSettingsHandler handler,
        ISteamTradingConsent consent,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await SteamOperatorResponse.FromAsync(
            await handler.HandleAsync(new UpdateSteamSettingsCommand(request.PollIntervalSeconds), cancellationToken),
            consent,
            cancellationToken));

    private static async Task<Ok<SteamOperatorResponse>> AcceptTermsAsync(
        AcceptSteamTermsHandler handler, ISteamTradingConsent consent, CancellationToken cancellationToken) =>
        TypedResults.Ok(await SteamOperatorResponse.FromAsync(
            await handler.HandleAsync(cancellationToken), consent, cancellationToken));
}

// The shared row plus the one thing only this venue has. Nested rather than flattened so the shared shape stays the
// shared shape, and so a venue-only field can never be mistaken for something every card can read.
public sealed record SteamOperatorResponse
{
    public required OperatorResponse Operator { get; init; }

    public DateTimeOffset? TermsAcceptedAt { get; init; }

    public static async Task<SteamOperatorResponse> FromAsync(
        OperatorView view, ISteamTradingConsent consent, CancellationToken cancellationToken) =>
        new()
        {
            Operator = OperatorResponse.From(view),
            TermsAcceptedAt = await consent.AcceptedAtAsync(cancellationToken),
        };
}

public sealed record SteamSettingsRequest
{
    public required int PollIntervalSeconds { get; init; }
}