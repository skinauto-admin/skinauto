using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

// TM's websocket publishes a numeric name_id, not a hash name, so the feed cannot be read without this
// dictionary. It exists purely to decode that wire format, which is why it lives with the adapter and not in the
// application layer: no other venue has the concept.
internal sealed class NameDictionarySeeder(INameIdCacheStore cache, ITmClient market)
{
    public async Task EnsureSeededAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        foreach (var game in Enum.GetValues<Game>())
        {
            try
            {
                if (!refresh && !await cache.IsEmptyAsync(game, cancellationToken))
                {
                    continue;
                }

                var names = await market.GetNamesDictionaryAsync(game, cancellationToken);
                if (names.Count > 0)
                {
                    await cache.ReplaceAllAsync(game, names, cancellationToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Game unreachable / no dictionary yet — skip; a later tick retries.
            }
        }
    }
}