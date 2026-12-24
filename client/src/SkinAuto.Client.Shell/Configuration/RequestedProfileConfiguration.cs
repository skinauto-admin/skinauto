using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;

namespace SkinAuto.Client.Shell.Configuration;

internal static class RequestedProfileConfiguration
{
    public static WebApplication UseRequestedProfile(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            // The SPA names the profile it is showing on every call. A request sent just before a switch was otherwise
            // answered for whichever profile was viewed when it arrived, and its data landed in the old profile's cache.
            // Checked against the store, because a per-profile service resolved for an unknown id would be created for it.
            if (Guid.TryParse(context.Request.Headers["X-Profile-Id"], out var profileId)
                && await context.RequestServices.GetRequiredService<IProfileStore>().FindAsync(profileId, context.RequestAborted) is not null)
            {
                context.RequestServices.GetRequiredService<ProfileScope>().SwitchTo(profileId);
            }

            await next();
        });

        return app;
    }
}