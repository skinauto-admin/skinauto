using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal static class TmHosts
{
    // The venue deletes an API key that exceeds 5 requests/second, so every call to it is spaced at most 4/s.
    public static readonly TimeSpan RequestInterval = TimeSpan.FromMilliseconds(250);

    public const string WebSocketUrl = "wss://wsprice.csgo.com/connection/websocket";

    public static Uri ApiBaseUrl(Game game) => game switch
    {
        Game.Cs2 => new Uri("https://market.csgo.com"),
        Game.Dota2 => new Uri("https://market.dota2.net"),
        Game.Rust => new Uri("https://rust.tm"),
        Game.Tf2 => new Uri("https://tf2.tm"),
        _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game."),
    };

    // Not derivable from the API host: Dota's market lives on market.dota2.net but its pictures on cdn.dota2.net.
    public static string ImageHost(Game game) => game switch
    {
        Game.Cs2 => "cdn2.csgo.com",
        Game.Dota2 => "cdn.dota2.net",
        Game.Rust => "cdn.rust.tm",
        Game.Tf2 => "cdn.tf2.tm",
        _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game."),
    };

    public static string Channel(Game game, Currency currency) => $"public:items:{game.AppId()}:{currency.Code}";
}