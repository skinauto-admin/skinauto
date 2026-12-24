using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Profiles;

// Which profile's rows and state the current unit of work may see. Scoped, never singleton: a singleton here is the old cross-profile leak
// one layer down - every API request and every worker pass would share one id, and one profile would quietly be
// served another's orders.
public sealed class ProfileScope
{
    public Guid? Current { get; private set; }

    public void SwitchTo(Guid profileId) => Current = profileId;

    public Guid Require() => Current
        ?? throw new DomainException(new DomainError("No profile is in scope.", nameof(ProfileScope)));
}