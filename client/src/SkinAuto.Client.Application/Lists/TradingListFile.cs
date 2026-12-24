using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SkinAuto.Client.Application.Lists;

public enum TradingListKind
{
    Buying,
    Selling,
}

// The file a Buying or Selling list is exported to and imported from. Plain JSON: a list
// holds no secrets, and someone may want to read or tweak it before importing it elsewhere.
public static class TradingListFile
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        // A hand-edited file that drops a field fails here, as "not a list file", rather than as a null deep in the domain.
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static byte[] Write<T>(TradingListKind kind, IReadOnlyList<T> items, DateTimeOffset exportedAt) =>
        JsonSerializer.SerializeToUtf8Bytes(new Document<T>(kind, CurrentVersion, exportedAt, items), Options);

    // The header is read on its own first: a selling file's items don't parse as buy items, and "wrong page" is the
    // useful answer for it, not "not a list file".
    public static IReadOnlyList<T> Read<T>(TradingListKind kind, byte[] file)
    {
        var header = Parse<Header>(file) ?? throw NotAListFile();
        if (header.Kind != kind)
        {
            throw Refused($"This is a {Name(header.Kind)} list - import it on the {Name(header.Kind)} page.");
        }

        if (header.Version > CurrentVersion)
        {
            throw Refused("This list comes from a newer version of SkinAuto. Update the app, then import it again.");
        }

        // Nullable annotations aren't enforced on a list's elements, so a stray null entry is caught here.
        return Parse<Document<T>>(file)?.Items is { } items && items.All(item => item is not null) ? items : throw NotAListFile();
    }

    // All or nothing: one bad item refuses the file before the list is touched, and says which item it was.
    public static T Build<T>(
        IOperatorRegistry operators, OperatorId venue, string? operatorRef, int index, string name, Func<OperatorRules, T> build)
    {
        var op = operators.All.FirstOrDefault(o => o.Id == venue)
            ?? throw Refused(index, name, "it's for a venue this version of SkinAuto doesn't support.");
        if (!op.OwnsRef(operatorRef))
        {
            throw Refused(index, name, "that market doesn't have a section for this item.");
        }

        try
        {
            return build(op.Rules);
        }
        catch (DomainException e)
        {
            throw Refused(index, name, e.Message);
        }
    }

    public static DomainException Refused(int index, string name, string reason) => Refused($"Item {index + 1} ({name}): {reason}");

    private static TResult? Parse<TResult>(byte[] file)
    {
        try
        {
            return JsonSerializer.Deserialize<TResult>(file, Options);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static DomainException NotAListFile() => Refused("This isn't a SkinAuto list file.");

    private static DomainException Refused(string message) => new(new DomainError(message, "file"));

    private static string Name(TradingListKind kind) => kind == TradingListKind.Buying ? "buying" : "selling";

    private sealed record Header(TradingListKind Kind, int Version);

    private sealed record Document<T>(TradingListKind Kind, int Version, DateTimeOffset ExportedAt, IReadOnlyList<T> Items);
}