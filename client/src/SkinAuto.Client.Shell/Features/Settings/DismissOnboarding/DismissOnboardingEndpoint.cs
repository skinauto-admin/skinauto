using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Settings.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Settings.DismissOnboarding;

internal sealed class DismissOnboardingEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/settings/onboarding/dismiss", HandleAsync).WithTags("Settings");

    private static async Task<NoContent> HandleAsync(DismissOnboardingHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}