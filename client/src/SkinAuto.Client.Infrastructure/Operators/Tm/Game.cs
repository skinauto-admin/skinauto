// TM fronts one host per game and Steam identifies each by appid. Both are this venue's routing detail, carried
// across the ports as an opaque ItemRef.OperatorRef that the domain stores and forwards but never reads.
namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal enum Game
{
    Cs2,
    Dota2,
    Rust,
    Tf2,
}

internal static class GameExtensions
{
    public static string Label(this Game game) => game switch
    {
        Game.Cs2 => "CS2",
        Game.Dota2 => "Dota 2",
        Game.Rust => "Rust",
        Game.Tf2 => "TF2",
        _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game."),
    };

    public static int AppId(this Game game) => game switch
    {
        Game.Cs2 => 730,
        Game.Dota2 => 570,
        Game.Rust => 252490,
        Game.Tf2 => 440,
        _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game."),
    };
}