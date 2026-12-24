using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Profiles.Queries;

public sealed class ListProfilesHandler(IProfileStore store, IViewedProfile viewed, ProfileServices runtime)
{
    public async Task<IReadOnlyList<ProfileView>> HandleAsync(CancellationToken cancellationToken = default) =>
        [.. (await store.ListAsync(cancellationToken)).Select(p => ProfileView.From(p, viewed.Current, runtime))];
}