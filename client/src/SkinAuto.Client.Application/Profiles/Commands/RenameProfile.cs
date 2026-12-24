using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Profiles.Commands;

public sealed record RenameProfileCommand(Guid Id, string Name);

public sealed class RenameProfileHandler(IProfileStore store, IViewedProfile viewed, ProfileServices runtime)
{
    public async Task<ProfileView> HandleAsync(RenameProfileCommand command, CancellationToken cancellationToken = default)
    {
        var profile = await store.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(new DomainError("That profile no longer exists.", nameof(command.Id)));

        if (await store.NameTakenAsync(command.Name, excluding: command.Id, cancellationToken))
        {
            throw new DomainException(new DomainError($"You already have a profile called \"{command.Name.Trim()}\".", nameof(command.Name)));
        }

        profile.Rename(command.Name);
        await store.UpdateAsync(profile, cancellationToken);
        return ProfileView.From(profile, viewed.Current, runtime);
    }
}