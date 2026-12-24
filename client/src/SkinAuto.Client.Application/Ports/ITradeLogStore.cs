using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Application.Ports;

public interface ITradeLogStore
{
    Task UpsertAsync(TradeLog log, CancellationToken cancellationToken = default);

    // For a caller that has learnt nothing about the trade but its status. Upserting a whole row there would paint the
    // placeholder headline back over a persona and avatar Steam had already given us.
    Task SetStatusAsync(string tradeOfferId, string status, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyList<string> tradeOfferIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TradeLog>> ListAsync(CancellationToken cancellationToken = default);
}