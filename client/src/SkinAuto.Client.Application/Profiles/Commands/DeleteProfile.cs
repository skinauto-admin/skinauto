using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Profiles.Commands;

// Irreversible, and it takes the profile's Steam authenticator with it - including the revocation code, which is what
// would otherwise let the user take that Steam account back. The dialog that warns them about that is the UI's job.
// Refusing to leave the account with no profile at all is this handler's.
public sealed class DeleteProfileHandler(
    IProfileStore store, IViewedProfile viewed, ProfileServices runtime, ProfilePurgeSignal purge, TimeProvider time)
{
    public async Task HandleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var profile = await store.FindAsync(id, cancellationToken)
            ?? throw new DomainException(new DomainError("That profile no longer exists.", nameof(id)));

        var remaining = (await store.ListAsync(cancellationToken)).Where(p => p.Id != id).ToList();
        if (remaining.Count == 0)
        {
            throw new DomainException(new DomainError("This is your only profile, so it cannot be deleted.", nameof(id)));
        }

        if (runtime.Existing<IBotState>(id) is { Current.IsTrading: true })
        {
            throw new DomainException(new DomainError("Stop this profile's bot before deleting it.", nameof(id)));
        }

        // Gone for the user now; the row itself goes once its resting trades are off the market (DeletedProfilePurge), and
        // everything it owns goes with it then, by cascade rather than by a sweep that could forget a table.
        profile.RequestDeletion(time.GetUtcNow());
        await store.UpdateAsync(profile, cancellationToken);
        purge.Wake();

        // And everything it was holding in memory - a ledger left behind would have the bot cancel orders for a profile
        // that no longer exists.
        runtime.Forget(id);

        // Deleting what you are looking at has to leave you looking at something.
        if (viewed.Current == id)
        {
            viewed.Switch(remaining[0].Id);
        }
    }
}