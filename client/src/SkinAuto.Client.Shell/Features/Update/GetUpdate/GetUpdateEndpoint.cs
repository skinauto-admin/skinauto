using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Updates;
using SkinAuto.Client.Shell.Endpoints;
using System.Reflection;

namespace SkinAuto.Client.Shell.Features.Update.GetUpdate;

internal sealed class GetUpdateEndpoint : IEndpoint
{
    private static readonly string Current = Format(Assembly.GetEntryAssembly()?.GetName().Version);

    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/update", Handle).WithTags("Update");

    private static Ok<UpdateResponse> Handle(UpdateState state) =>
        TypedResults.Ok(new UpdateResponse { Current = Current, Version = state.Current?.Version, Notes = state.Current?.Notes });

    private static string Format(Version? version) =>
        version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
}

public sealed record UpdateResponse
{
    public required string Current { get; init; }

    // Null while there is nothing newer than the running build (or it is a dev run).
    public string? Version { get; init; }

    public string? Notes { get; init; }
}