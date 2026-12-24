using SkinAuto.Client.Application.Profiles;

namespace SkinAuto.Client.Shell.Features.Profiles;

public sealed record ProfileResponse
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required bool Viewed { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required bool Buying { get; init; }

    public required bool Selling { get; init; }

    public static ProfileResponse From(ProfileView view) =>
        new()
        {
            Id = view.Id,
            Name = view.Name,
            Viewed = view.Viewed,
            CreatedAt = view.CreatedAt,
            Buying = view.Status.Buying,
            Selling = view.Status.Selling,
        };
}