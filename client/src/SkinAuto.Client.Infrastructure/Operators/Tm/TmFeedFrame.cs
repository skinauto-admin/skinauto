using System.Globalization;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

// One frame off TM's price channel: which item (by name_id) and its price in TM's integer units. The field names have
// changed under us before, so each value is read from any of the names it has gone by, as a number or a string.
internal static class TmFeedFrame
{
    public static (long NameId, decimal PriceUnits)? Read(ReadOnlyMemory<byte> data)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(data);
        }
        catch (JsonException)
        {
            // A frame we cannot read is a listing we did not see, not a reason to drop the connection's callback.
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !TryReadLong(root, out var nameId, "name_id", "i", "id")
                || !TryReadPrice(root, out var priceUnits, "price", "p"))
            {
                return null;
            }

            return (nameId, priceUnits);
        }
    }

    private static bool TryReadLong(JsonElement root, out long value, params string[] names)
    {
        foreach (var name in names)
        {
            if (root.TryGetProperty(name, out var element))
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value))
                {
                    return true;
                }

                if (element.ValueKind == JsonValueKind.String && long.TryParse(element.GetString(), out value))
                {
                    return true;
                }
            }
        }

        value = 0;
        return false;
    }

    private static bool TryReadPrice(JsonElement root, out decimal value, params string[] names)
    {
        foreach (var name in names)
        {
            if (root.TryGetProperty(name, out var element))
            {
                value = ReadUnits(element);
                if (value > 0)
                {
                    return true;
                }
            }
        }

        value = 0;
        return false;
    }

    private static decimal ReadUnits(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number => element.GetDecimal(),
        JsonValueKind.String when decimal.TryParse(element.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var value) => value,
        _ => 0m,
    };
}