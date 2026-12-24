using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Domain.Accounts;

// One trading identity: a Steam account plus everything scoped to it - venue credentials and configs, buy and sell
// lists, purchase and trade logs. Profiles own rows. The selector only changes which
// one is on screen, so a profile is never "the active one" to the engine - every profile trades at once.
public sealed class Profile
{
    public const int NameMaxLength = 40;

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastViewedAt { get; private set; }

    // Whether a stop took down everything this profile had resting. Off from the moment it starts trading, so a hard kill
    // - which never reaches that stop - leaves it off, and only those profiles cost a venue sweep at the next startup.
    public bool TradesCleared { get; private set; }

    // Set by a delete, which the user sees as done at once. The row outlives it until its resting trades are off the
    // market - its keys and item lists are what that cleanup needs - and every query but the cleanup's stops seeing it.
    public DateTimeOffset? DeletionRequestedAt { get; private set; }

    public static Profile Create(string name, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = Validated(name),
            CreatedAt = now,
            LastViewedAt = now,
        };

    public void Rename(string name) => Name = Validated(name);

    public void View(DateTimeOffset now) => LastViewedAt = now;

    public void StartTrading() => TradesCleared = false;

    public void ClearTrades() => TradesCleared = true;

    public void RequestDeletion(DateTimeOffset now) => DeletionRequestedAt ??= now;

    private static string Validated(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new DomainException(new DomainError("Profile name must be provided.", nameof(name)));
        }

        return trimmed.Length > NameMaxLength
            ? throw new DomainException(
                new DomainError($"Profile name cannot be longer than {NameMaxLength} characters.", nameof(name)))
            : trimmed;
    }

    private Profile()
    {
    }
}