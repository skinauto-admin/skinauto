using Microsoft.Extensions.DependencyInjection;

namespace SkinAuto.Client.Application.Profiles;

// A scope factory whose scopes are already open on one profile. Per-profile services that make their own scopes take
// this instead of the root factory - otherwise they would open on whichever profile the user happens to be looking at,
// which is the cross-profile leak this whole design exists to prevent.
public sealed class ProfileScopeFactory(IServiceScopeFactory inner, Guid profileId) : IServiceScopeFactory
{
    public IServiceScope CreateScope()
    {
        var scope = inner.CreateScope();
        scope.ServiceProvider.GetRequiredService<ProfileScope>().SwitchTo(profileId);
        return scope;
    }
}