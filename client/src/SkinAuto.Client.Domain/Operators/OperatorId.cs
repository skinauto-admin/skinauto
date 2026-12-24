namespace SkinAuto.Client.Domain.Operators;

// Append-only, and persisted as a string: reordering or removing a value would repoint existing rows.
public enum OperatorId
{
    Steam,

    // market.csgo.com, market.dota2.net, rust.tm, tf2.tm - one account and one API key across all four, which is why
    // they are one operator. Named for the family (historically csgo.tm/dota2.tm) rather than any single host.
    Tm,
}