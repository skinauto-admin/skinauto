using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Infrastructure.Accounts;

// The singleton the app opens on, behind a port so the handlers do not reach into Infrastructure for it. Distinct from
// ProfileScope, which is per unit of work: this one says what the *next* scope should open on.
internal sealed class ViewedProfile(ActiveProfileStore store) : IViewedProfile
{
    public Guid? Current => store.Current;

    public void Switch(Guid profileId) => store.SetProfile(profileId);
}