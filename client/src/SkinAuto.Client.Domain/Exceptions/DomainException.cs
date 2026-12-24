namespace SkinAuto.Client.Domain.Exceptions;

public sealed record DomainError(string Message, string? Field = null);

public class DomainException(params IEnumerable<DomainError> errors)
    : Exception(string.Join("; ", errors.Select(e => e.Message)))
{
    public IReadOnlyCollection<DomainError> Errors { get; } = [.. errors];
}