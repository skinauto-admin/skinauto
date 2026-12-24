namespace SkinAuto.Client.Shell.ExceptionHandlers;

public sealed record ProblemResponse
{
    public required string Title { get; init; }

    public required string Detail { get; init; }

    public IReadOnlyCollection<ProblemError> Errors { get; init; } = [];
}

public sealed record ProblemError(string Message, string? Field);