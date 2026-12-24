namespace SkinAuto.Client.Application.Ports.Operators;

// Sold items the venue is waiting for us to hand over. A venue implements this only when delivery is the seller's job -
// in p2p the counterparty is a person, so the venue can only describe the offer and we have to create it.
public interface IOperatorHandover
{
    Task<IReadOnlyList<PendingHandover>> GetPendingHandoversAsync(CancellationToken cancellationToken = default);

    // Tells the venue the offer is up so it can watch for the buyer accepting. Best-effort: a venue that refuses the ack
    // has still been delivered to, and failing the handover over a bookkeeping call would strand a sale that went through.
    //
    // Takes the handover's own OperatorRef, not just the offer id: a venue split across sub-venues serves each from its own
    // host, and an ack posted to the wrong one is silently lost - the sale then expires into a refund and a penalty.
    Task AckHandoverAsync(TradeOfferId offer, string? operatorRef, CancellationToken cancellationToken = default);
}

public sealed record PendingHandover(TradeOfferDraft Draft, string? OperatorRef = null);