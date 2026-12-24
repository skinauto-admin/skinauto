// TM's name_id dictionary, one row per item per game. Nothing generic about it: the websocket publishes a numeric
// name_id instead of a hash name, and no other venue has the concept.
namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal sealed class NameIdCache
{
    public Game Game { get; set; }

    public long NameId { get; set; }

    public required string MarketHashName { get; set; }
}