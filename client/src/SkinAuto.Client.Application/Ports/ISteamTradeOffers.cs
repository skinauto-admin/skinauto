namespace SkinAuto.Client.Application.Ports;

// The one Steam capability Sending was missing: moving an item. The sending design assumed the venue's bot creates every offer and we
// only accept, which is false for a p2p account - there no bot exists, so the offer has to come from this session.
public interface ISteamTradeOffers
{
    // Null when the session is unusable; a Rejected result when Steam refused the offer itself.
    Task<TradeOfferSendResult?> SendAsync(TradeOfferDraft draft, CancellationToken cancellationToken = default);

    Task<bool> CancelAsync(TradeOfferId offer, CancellationToken cancellationToken = default);

    // Null when the session is unusable or Steam does not know the offer.
    Task<IncomingOffer?> FindAsync(TradeOfferId offer, CancellationToken cancellationToken = default);

    Task<bool> AcceptAsync(IncomingOffer offer, CancellationToken cancellationToken = default);
}

// An offer someone else sent us, as Steam itself describes it - never as the venue does, because the venue only knows the
// id and accepting is the one step that moves our items if the offer asks for any.
public sealed record IncomingOffer(
    TradeOfferId Id, SteamAccount Partner, bool Active, bool Ours, int Giving, IReadOnlyList<long> Receiving)
{
    // Only an offer that takes nothing from us may be accepted unattended. Anything that gives an item away is a decision
    // the user makes, however well its id matches a purchase.
    public bool IsSafeToAccept => Active && !Ours && Giving == 0 && Receiving.Count > 0;

    public bool Delivers(long asset) => Receiving.Contains(asset);
}

// Everything the venue hands us to build one offer. Message is the venue's tracking hash and travels verbatim - it is how
// the delivery is attributed, so an empty or edited one loses the sale even though Steam accepts the trade.
public sealed record TradeOfferDraft(
    SteamAccount Partner,
    string AccessToken,
    string Message,
    IReadOnlyList<TradeOfferAsset> Items);

public sealed record TradeOfferAsset(int AppId, int ContextId, long AssetId, int Amount = 1);

public sealed record TradeOfferSendResult(TradeOfferId? Offer, bool NeedsConfirmation, string? Error)
{
    public static TradeOfferSendResult Sent(TradeOfferId offer, bool needsConfirmation) => new(offer, needsConfirmation, null);

    public static TradeOfferSendResult Rejected(string? error) => new(null, false, error ?? "Steam gave no reason.");

    public bool Accepted => Offer is not null;
}

// Steam's own id for a trade offer, and the id a type-2 confirmation carries as its creator_id - which is what lets the
// confirmation engine match an offer we just sent without trusting anything but Steam.
public readonly record struct TradeOfferId(string Value)
{
    public override string ToString() => Value;
}

// A Steam account on the other side of a trade. The venue reports the 32-bit account id while Steam's trade-offer form
// wants the 64-bit steamid, and getting that wrong sends the item to a stranger - so the conversion lives here once.
public readonly record struct SteamAccount
{
    private const ulong SteamIdBase = 76561197960265728UL;

    private SteamAccount(ulong steamId64) => SteamId64 = steamId64;

    public ulong SteamId64 { get; }

    public uint AccountId => (uint)(SteamId64 - SteamIdBase);

    // Accepts either width, because the venues are not consistent about which they report: no real account id ever reaches
    // the 64-bit base, so the magnitude identifies the shape unambiguously.
    public static SteamAccount FromEither(ulong value) => new(value >= SteamIdBase ? value : SteamIdBase + value);

    public override string ToString() => SteamId64.ToString();
}