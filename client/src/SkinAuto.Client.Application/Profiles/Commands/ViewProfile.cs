using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Profiles.Commands;

// The selector, and only the selector: switching what is on screen stops nothing and starts nothing.
public sealed class ViewProfileHandler(IProfileStore store, IViewedProfile viewed, ProfileServices runtime)
{
    public async Task<ProfileView> HandleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var profile = await store.FindAsync(id, cancellationToken)
            ?? throw new DomainException(new DomainError("That profile no longer exists.", nameof(id)));

        profile.View(DateTimeOffset.UtcNow);
        await store.UpdateAsync(profile, cancellationToken);
        viewed.Switch(profile.Id);
        return ProfileView.From(profile, viewed.Current, runtime);
    }
}