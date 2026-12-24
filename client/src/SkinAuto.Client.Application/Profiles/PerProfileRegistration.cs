using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Profiles;

public static class PerProfileRegistration
{
    /// The two pieces everything profile-scoped needs, including the DbContext - so Infrastructure can ask for them
    /// without pulling in the whole Application layer. TryAdd, because both layers call this and neither owns it.
    public static IServiceCollection AddProfileScoping(this IServiceCollection services)
    {
        services.TryAddSingleton<ProfileServices>();

        // Opens on the profile being viewed, which is what an API request wants. A worker pass overrides it per profile
        // through ProfileScopeFactory, because what is on screen has nothing to do with what is trading.
        services.TryAddScoped(sp =>
        {
            var scope = new ProfileScope();
            if (sp.GetService<IViewedProfile>()?.Current is { } profileId)
            {
                scope.SwitchTo(profileId);
            }

            return scope;
        });

        return services;
    }

    /// Registers a service that behaves like a singleton *within a profile*: resolved from any scope, it hands back the
    /// one instance belonging to that scope's profile. The factory may pull singletons and other per-profile services off
    /// the provider, but never a scoped one: the instance outlives the scope that first asked for it. For the same reason
    /// it must not implement IDisposable - ProfileServices owns it, but the first scope to resolve it would dispose it.
    /// Cleanup on a deleted profile goes through IProfileBound instead.
    public static IServiceCollection AddPerProfile<TService>(
        this IServiceCollection services, Func<IServiceProvider, Guid, TService> create)
        where TService : class =>
        services.AddScoped(sp =>
        {
            var profileId = sp.GetRequiredService<ProfileScope>().Require();
            return sp.GetRequiredService<ProfileServices>().For(profileId, () => create(sp, profileId));
        });

    public static IServiceCollection AddPerProfile<TService>(this IServiceCollection services)
        where TService : class, new() =>
        services.AddPerProfile((_, _) => new TService());
}