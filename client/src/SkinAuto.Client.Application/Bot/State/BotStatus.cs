namespace SkinAuto.Client.Application.Bot.State;

// What the bot is doing with one venue, right now. Every venue has one, including those with no push feed at all: the
// question "is the bot working this market, and is it going wrong?" has an answer for all of them, where the old BotFeed
// could only answer it for a venue that streams.
//
// Deliberately silent about *how* the venue is reached. Whether a websocket is up or we are asking on a timer is the
// adapter's business and tells the user nothing they can act on - one venue has a feed and another never will.
public enum VenueActivity
{
    // The bot is not trading, so there is nothing to report about this venue.
    Idle,

    // Running, but this venue has not completed a pass yet. A few seconds at start-up, longer for a venue whose first
    // pass is slow - and saying "working" through it would be a claim nothing has yet earned.
    Starting,

    // Running, and the venue's last pass went through.
    Working,

    // Running, and the venue's last pass threw. The bot carries on - a venue failing does not stop the others, and its
    // next pass may well succeed - but everything else on the card reads as healthy, so this has to be said out loud.
    Failing,
}

public sealed record BotStatus(bool Buying, bool Selling, DateTimeOffset? LastEventAt)
{
    // What a profile nobody has started reads as. A profile with no running state at all has exactly this status, so the
    // list of profiles can answer for one without building it an engine first.
    public static readonly BotStatus Idle = new(false, false, null);

    public bool IsTrading => Buying || Selling;
}