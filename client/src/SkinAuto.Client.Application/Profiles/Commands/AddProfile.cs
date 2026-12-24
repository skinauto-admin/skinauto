using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Profiles.Commands;

public sealed record AddProfileCommand(string Name);

public sealed class AddProfileHandler(IProfileStore store, IViewedProfile viewed, ProfileServices runtime)
{
    public async Task<ProfileView> HandleAsync(AddProfileCommand command, CancellationToken cancellationToken = default)
    {
        if (await store.NameTakenAsync(command.Name, excluding: null, cancellationToken))
        {
            throw new DomainException(new DomainError($"You already have a profile called \"{command.Name.Trim()}\".", nameof(command.Name)));
        }

        // Empty on purpose: a new profile has no Steam account until the user links one, and the UI lands them on the
        // Steam section to do exactly that.
        var profile = await store.CreateAsync(command.Name, cancellationToken);
        return ProfileView.From(profile, viewed.Current, runtime);
    }
}