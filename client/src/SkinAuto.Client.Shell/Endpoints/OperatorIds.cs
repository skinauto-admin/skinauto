using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Shell.Endpoints;

internal static class OperatorIds
{
    public static string Name(OperatorId id) => id.ToString().ToLowerInvariant();

    public static string? NameOrNull(OperatorId? id) => id is { } known ? Name(known) : null;

    public static OperatorId Parse(string? value) =>
        Enum.TryParse<OperatorId>(value, ignoreCase: true, out var id) && Enum.IsDefined(id)
            ? id
            : throw new DomainException(new DomainError($"Unknown operator: {value}", "operator"));
}