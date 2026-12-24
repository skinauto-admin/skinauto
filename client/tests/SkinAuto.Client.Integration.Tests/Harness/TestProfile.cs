using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Infrastructure.Persistence;

namespace SkinAuto.Client.Integration.Tests.Harness;

internal static class TestProfile
{
    // The bootstrapper does this at startup. Migrating here rather than relying on the caller having done it already:
    // half these fixtures initialize after this call, and a profile needs a table to live in.
    public static ServiceProvider WithViewedProfile(this ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ClientDbInitializer>().InitializeAsync().GetAwaiter().GetResult();
        // Built by hand: these fixtures wire Infrastructure alone, without the Application layer that registers it.
        new EnsureViewedProfileHandler(
                scope.ServiceProvider.GetRequiredService<IProfileStore>(), scope.ServiceProvider.GetRequiredService<IViewedProfile>())
            .HandleAsync().GetAwaiter().GetResult();
        return provider;
    }
}