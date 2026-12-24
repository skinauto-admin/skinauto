using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Domain.Accounts;

namespace SkinAuto.Client.Application.Profiles;

// Viewed and trading are separate questions, and the whole design rests on their being separate: the selector moves what
// is on screen and stops nothing, so every profile reports what its own engine is doing.
public sealed record ProfileView(Guid Id, string Name, bool Viewed, DateTimeOffset CreatedAt, BotStatus Status)
{
    // The runtime rather than a status, so there is one place that knows where a profile's status comes from. A profile
    // with no engine yet is idle, which is the honest answer and costs nothing to give.
    public static ProfileView From(Profile profile, Guid? viewed, ProfileServices runtime) =>
        new(
            profile.Id,
            profile.Name,
            profile.Id == viewed,
            profile.CreatedAt,
            runtime.Existing<IBotState>(profile.Id)?.Current ?? BotStatus.Idle);
}