using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Domain.Operators;

// Variant is a free string only the owning operator interprets (TM's doppler phase today); the domain needs
// it solely to tell two variants of one skin apart. OperatorRef is opaque routing data the operator stamps and reads
// back — TM puts its game there, which is how one operator serves four TM domains without the domain
// knowing games exist.
public sealed record ItemRef
{
    public ItemRef(string marketHashName, string? variant = null, string? operatorRef = null)
    {
        if (string.IsNullOrWhiteSpace(marketHashName))
        {
            throw new DomainException(new DomainError("Market hash name must be provided.", nameof(marketHashName)));
        }

        MarketHashName = marketHashName.Trim();
        Variant = string.IsNullOrWhiteSpace(variant) ? null : variant.Trim();
        OperatorRef = string.IsNullOrWhiteSpace(operatorRef) ? null : operatorRef.Trim();
    }

    public string MarketHashName { get; }

    public string? Variant { get; }

    public string? OperatorRef { get; }
}