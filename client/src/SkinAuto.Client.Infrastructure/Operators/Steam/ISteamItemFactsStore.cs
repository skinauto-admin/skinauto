namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal interface ISteamItemFactsStore
{
    Task<SteamItemFacts?> FindAsync(int appId, string marketHashName, CancellationToken cancellationToken = default);

    Task SaveAsync(SteamItemFacts facts, CancellationToken cancellationToken = default);
}