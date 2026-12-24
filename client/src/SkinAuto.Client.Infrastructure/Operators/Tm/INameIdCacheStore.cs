namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal interface INameIdCacheStore
{
    Task<bool> IsEmptyAsync(Game game, CancellationToken cancellationToken = default);

    Task ReplaceAllAsync(Game game, IReadOnlyList<NameIdEntry> entries, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<long, string>> SnapshotAsync(Game game, CancellationToken cancellationToken = default);

    Task<Game?> ResolveGameAsync(string marketHashName, CancellationToken cancellationToken = default);
}