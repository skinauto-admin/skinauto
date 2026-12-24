using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Integration.Tests.Operators;

// Lives here rather than with the application tests because the seeder is market.csgo plumbing: name_id only exists
// to decode that venue's websocket frames, so it moved into the adapter with the multi-venue refactor.
public class NameDictionarySeederTests
{
    private static readonly int GameCount = Enum.GetValues<Game>().Length;

    private static Mock<INameIdCacheStore> Cache(bool empty)
    {
        var cache = new Mock<INameIdCacheStore>();
        cache.Setup(c => c.IsEmptyAsync(It.IsAny<Game>(), It.IsAny<CancellationToken>())).ReturnsAsync(empty);
        return cache;
    }

    private static Mock<ITmClient> Market(params NameIdEntry[] entries)
    {
        var market = new Mock<ITmClient>();
        market.Setup(m => m.GetNamesDictionaryAsync(It.IsAny<Game>(), It.IsAny<CancellationToken>())).ReturnsAsync(entries);
        return market;
    }

    [Test]
    public async Task EnsureSeeded_WhenCacheEmpty_FetchesAndReplacesEveryGame()
    {
        var cache = Cache(empty: true);
        var market = Market(new NameIdEntry(1, "AK-47"));

        await new NameDictionarySeeder(cache.Object, market.Object).EnsureSeededAsync();

        cache.Verify(c => c.ReplaceAllAsync(It.IsAny<Game>(), It.IsAny<IReadOnlyList<NameIdEntry>>(), It.IsAny<CancellationToken>()), Times.Exactly(GameCount));
    }

    [Test]
    public async Task EnsureSeeded_WhenCachePopulated_SkipsFetch()
    {
        var cache = Cache(empty: false);
        var market = Market(new NameIdEntry(1, "AK-47"));

        await new NameDictionarySeeder(cache.Object, market.Object).EnsureSeededAsync();

        market.Verify(m => m.GetNamesDictionaryAsync(It.IsAny<Game>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task EnsureSeeded_Refresh_FetchesEvenWhenPopulated()
    {
        var cache = Cache(empty: false);
        var market = Market(new NameIdEntry(1, "AK-47"));

        await new NameDictionarySeeder(cache.Object, market.Object).EnsureSeededAsync(refresh: true);

        market.Verify(m => m.GetNamesDictionaryAsync(It.IsAny<Game>(), It.IsAny<CancellationToken>()), Times.Exactly(GameCount));
    }

    [Test]
    public async Task EnsureSeeded_EmptyDictionary_DoesNotReplace()
    {
        var cache = Cache(empty: true);

        await new NameDictionarySeeder(cache.Object, Market().Object).EnsureSeededAsync();

        cache.Verify(c => c.ReplaceAllAsync(It.IsAny<Game>(), It.IsAny<IReadOnlyList<NameIdEntry>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task EnsureSeeded_WhenMarketThrows_IsSwallowed()
    {
        var cache = Cache(empty: true);
        var market = new Mock<ITmClient>();
        market.Setup(m => m.GetNamesDictionaryAsync(It.IsAny<Game>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());

        await new NameDictionarySeeder(cache.Object, market.Object).EnsureSeededAsync();

        cache.Verify(c => c.ReplaceAllAsync(It.IsAny<Game>(), It.IsAny<IReadOnlyList<NameIdEntry>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}