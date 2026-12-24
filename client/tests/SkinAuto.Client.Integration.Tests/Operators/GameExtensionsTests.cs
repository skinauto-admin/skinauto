using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Integration.Tests.Operators;

// Game is internal to the TM adapter now, so the cases name it as a string rather than exposing the enum on a
// public test signature.
public class GameExtensionsTests
{
    [TestCase("Cs2", 730)]
    [TestCase("Dota2", 570)]
    [TestCase("Rust", 252490)]
    [TestCase("Tf2", 440)]
    public void AppId_MapsEachGame(string game, int appId) =>
        Assert.That(Enum.Parse<Game>(game).AppId(), Is.EqualTo(appId));

    [Test]
    public void AppId_UnknownGame_Throws() =>
        Assert.That(() => ((Game)99).AppId(), Throws.TypeOf<ArgumentOutOfRangeException>());
}