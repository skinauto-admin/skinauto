using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Infrastructure.Persistence;

namespace SkinAuto.Client.Infrastructure.Profiles;

// Every profile trades at once, so a worker pass is a pass per profile. They run together rather than one after
// another: the venue rate limiter is shared and per-IP, so serialising them would make the last profile wait out every
// earlier profile's full cycle and buy nothing for it.
//
// Deliberately not a hosted service per profile. A worker set per profile would have to be started, stopped and
// disposed in step with add and delete; asking the database who exists each pass reaches the same
// place and cannot drift out of step with it.
internal sealed class ProfileRuntimes(
    IServiceScopeFactory scopes,
    ILogger<ProfileRuntimes> logger)
{
    public async Task<IReadOnlyList<Guid>> LiveAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ClientDbContext>()
            .Profiles.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).Select(p => p.Id).ToListAsync(cancellationToken);
    }

    public async Task ForEachAsync(Func<IServiceProvider, Task> pass, CancellationToken cancellationToken) =>
        await ForEachAsync<object?>(
            async services =>
            {
                await pass(services);
                return null;
            },
            cancellationToken);

    /// What each profile's pass returned, with the profiles that threw simply absent.
    public async Task<IReadOnlyList<T>> ForEachAsync<T>(
        Func<IServiceProvider, Task<T>> pass, CancellationToken cancellationToken)
    {
        var profiles = await LiveAsync(cancellationToken);
        var results = await Task.WhenAll(profiles.Select(id => RunAsync(id, pass)));
        return [.. results.Where(r => r.Ran).Select(r => r.Result!)];
    }

    private async Task<(bool Ran, T? Result)> RunAsync<T>(
        Guid profileId, Func<IServiceProvider, Task<T>> pass)
    {
        using var scope = new ProfileScopeFactory(scopes, profileId).CreateScope();
        try
        {
            return (true, await pass(scope.ServiceProvider));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // One profile failing must not take the others down with it; the next pass retries.
            logger.ProfilePassFailed(profileId, e);
            return (false, default);
        }
    }
}