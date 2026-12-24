using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Buying;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Selling;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Persistence;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Steam;

internal sealed class DeviceBackupService(
    IServiceScopeFactory scopeFactory, IViewedProfile viewed, IUiNotifier notifier, LinkedSteamAccounts linked) : IDeviceBackupService
{
    // v3 is one file for every profile, and carries the buy and sell lists with them.
    private const byte Version = 3;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;
    private const int HeaderSize = 1 + SaltSize + NonceSize + TagSize;
    private const int Iterations = 210_000;
    private const string CorruptOrWrongPassphrase = "Invalid passphrase or corrupted backup.";

    // ISecretStore is addressed by name and cannot be listed, so a slot missing here silently would not be backed up.
    private static readonly string[] Slots = [SecretNames.ApiKeySlot];

    public async Task<byte[]> ExportAsync(string passphrase, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(passphrase))
        {
            throw new InvalidOperationException("A passphrase is required.");
        }

        var profiles = new List<BackedUpProfile>();
        foreach (var (id, name) in await ProfilesAsync(cancellationToken))
        {
            using var scope = Scope(id);
            profiles.Add(await ProfileAsync(name, scope.ServiceProvider, cancellationToken));
        }

        // One file for the account, so "nothing to back up" is only true when no profile has anything.
        if (profiles.TrueForAll(p => p.IsEmpty))
        {
            throw new InvalidOperationException("Nothing to back up yet. Connect Steam or add a market key first.");
        }

        return Encrypt(JsonSerializer.SerializeToUtf8Bytes(new BackupPayload(profiles)), passphrase);
    }

    public async Task ImportAsync(byte[] backup, string passphrase, CancellationToken cancellationToken = default)
    {
        var incoming = Restored(Decrypt(backup, passphrase));
        await RefuseUnfitAsync(incoming, cancellationToken);

        // Adding rather than overwriting: the file is the transfer, and a user importing one account's backup must not
        // lose the accounts already on this machine. The exception is an install nobody has used yet, below.
        var target = await UnusedSoleProfileAsync(cancellationToken);
        Guid? first = null;
        foreach (var profile in incoming)
        {
            var id = target ?? await CreateAsync(profile.Name, cancellationToken);
            target = null;
            first ??= id;
            using var scope = Scope(id);
            await RestoreAsync(scope.ServiceProvider, profile, cancellationToken);
        }

        // Land on what was just restored. Without this the user is still looking at the profile they imported from, which
        // after a merge is the one profile in the app the file did not fill.
        if (first is { } restored)
        {
            viewed.Switch(restored);
        }

        notifier.SteamStatusChanged();
    }

    // Everything that can refuse an import is asked before the first write. Restoring writes profile by profile and secret
    // by secret, each through its own scope, so a refusal halfway through used to leave a half-restored profile behind -
    // and the retry then added a second one beside it.
    private async Task RefuseUnfitAsync(IReadOnlyList<BackedUpProfile> incoming, CancellationToken cancellationToken)
    {
        foreach (var steamId in incoming.Select(p => p.Steam?.SteamId).OfType<ulong>())
        {
            if (await linked.ProfileHoldingAsync(steamId, excluding: Guid.Empty, cancellationToken) is { } holder)
            {
                throw new InvalidOperationException(
                    $"This backup's Steam account is already on the \"{holder}\" profile here. Delete that profile first to restore it.");
            }
        }

        using var scope = scopeFactory.CreateScope();
        var operators = scope.ServiceProvider.GetRequiredService<IOperatorRegistry>();
        foreach (var profile in incoming)
        {
            foreach (var item in profile.BuyItems)
            {
                if (Rules(operators, item.Operator) is { } rules)
                {
                    item.ToDomain(rules);
                }
            }

            foreach (var item in profile.SellItems)
            {
                if (Rules(operators, item.Operator) is { } rules)
                {
                    item.ToDomain(rules);
                }
            }
        }
    }

    private IServiceScope Scope(Guid profileId) => new ProfileScopeFactory(scopeFactory, profileId).CreateScope();

    private async Task<IReadOnlyList<(Guid Id, string Name)>> ProfilesAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var profiles = await scope.ServiceProvider.GetRequiredService<IProfileStore>().ListAsync(cancellationToken);
        return [.. profiles.Select(p => (p.Id, p.Name))];
    }

    // A fresh install provisions one empty profile on sign-in. Restoring a three-profile backup onto it should leave three
    // profiles, not four with a dead one beside them - so an untouched sole profile is filled instead of added to.
    private async Task<Guid?> UnusedSoleProfileAsync(CancellationToken cancellationToken)
    {
        var profiles = await ProfilesAsync(cancellationToken);
        if (profiles.Count != 1)
        {
            return null;
        }

        using var scope = Scope(profiles[0].Id);
        return (await ProfileAsync(profiles[0].Name, scope.ServiceProvider, cancellationToken)).IsEmpty
            ? profiles[0].Id
            : null;
    }

    private async Task<Guid> CreateAsync(string name, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IProfileStore>();

        // The imported name with a number after it, so an import never renames or replaces a profile already here.
        var candidate = name;
        var suffix = 2;
        while (await store.NameTakenAsync(candidate, excluding: null, cancellationToken))
        {
            candidate = $"{name} ({suffix++})";
        }

        return (await store.CreateAsync(candidate, cancellationToken)).Id;
    }

    private static async Task<BackedUpProfile> ProfileAsync(
        string name, IServiceProvider services, CancellationToken cancellationToken)
    {
        var secrets = services.GetRequiredService<ISecretStore>();
        var refreshToken = await secrets.GetAsync(SecretNames.SteamMobileRefreshToken, cancellationToken);
        // Not keyed on the refresh token: an authenticator can be linked on a profile whose session has since expired, and
        // its revocation code is the one thing in here nobody can get back any other way.
        var steam = new BackedUpSteam(
            refreshToken is null ? null : await services.GetRequiredService<ISteamSessionManager>().GetSteamIdAsync(cancellationToken),
            await secrets.GetAsync(SecretNames.SteamSharedSecret, cancellationToken),
            await secrets.GetAsync(SecretNames.SteamIdentitySecret, cancellationToken),
            await secrets.GetAsync(SecretNames.SteamDeviceId, cancellationToken),
            await secrets.GetAsync(SecretNames.SteamRevocationCode, cancellationToken),
            refreshToken);

        return new BackedUpProfile(
            name,
            steam.IsEmpty ? null : steam,
            await VenuesAsync(services, secrets, cancellationToken),
            [.. (await services.GetRequiredService<IBuyItemStore>().ListAsync(cancellationToken)).Select(BuyItemSnapshot.From)],
            [.. (await services.GetRequiredService<ISellItemStore>().ListAsync(cancellationToken)).Select(SellItemSnapshot.From)],
            await services.GetRequiredService<ISteamTradingConsent>().AcceptedAtAsync(cancellationToken));
    }

    private static async Task RestoreAsync(
        IServiceProvider services, BackedUpProfile profile, CancellationToken cancellationToken)
    {
        var secrets = services.GetRequiredService<ISecretStore>();
        if (profile.Steam is { } steam)
        {
            await SetIfPresent(secrets, SecretNames.SteamMobileRefreshToken, steam.MobileRefreshToken, cancellationToken);
            await SetIfPresent(secrets, SecretNames.SteamSharedSecret, steam.SharedSecret, cancellationToken);
            await SetIfPresent(secrets, SecretNames.SteamIdentitySecret, steam.IdentitySecret, cancellationToken);
            await SetIfPresent(secrets, SecretNames.SteamDeviceId, steam.DeviceId, cancellationToken);
            await SetIfPresent(secrets, SecretNames.SteamRevocationCode, steam.RevocationCode, cancellationToken);

            if (steam is { SharedSecret: not null, IdentitySecret: not null, SteamId: not null })
            {
                var db = services.GetRequiredService<ClientDbContext>();
                await SteamAuthenticatorRow.UpsertAsync(db, steam.SteamId.Value, backupsAcknowledged: true, cancellationToken);
            }
        }

        await RestoreVenuesAsync(services, secrets, profile.Venues, cancellationToken);
        await RestoreItemsAsync(services, profile, cancellationToken);
        if (profile.SteamConsentAcceptedAt is { } acceptedAt)
        {
            await services.GetRequiredService<ISteamTradingConsent>().RestoreAsync(acceptedAt, cancellationToken);
        }

        // The session cache was built before these secrets existed, so it still says this profile has no Steam account.
        services.GetRequiredService<ISteamSessionManager>().Invalidate();
    }

    private static async Task RestoreItemsAsync(
        IServiceProvider services, BackedUpProfile profile, CancellationToken cancellationToken)
    {
        var operators = services.GetRequiredService<IOperatorRegistry>();
        var buys = services.GetRequiredService<IBuyItemStore>();
        var sells = services.GetRequiredService<ISellItemStore>();

        foreach (var item in profile.BuyItems)
        {
            // A venue this build no longer knows has no rules to validate against, so its items cannot come back.
            if (Rules(operators, item.Operator) is { } rules)
            {
                await buys.AddAsync(item.ToDomain(rules), cancellationToken);
            }
        }

        foreach (var item in profile.SellItems)
        {
            if (Rules(operators, item.Operator) is { } rules)
            {
                await sells.AddAsync(item.ToDomain(rules), cancellationToken);
            }
        }
    }

    private static OperatorRules? Rules(IOperatorRegistry operators, OperatorId id) =>
        operators.All.FirstOrDefault(o => o.Id == id)?.Rules;

    private static async Task<List<BackedUpVenue>> VenuesAsync(IServiceProvider services, ISecretStore secrets, CancellationToken cancellationToken)
    {
        var operators = services.GetRequiredService<IOperatorRegistry>().All;
        var configs = await services.GetRequiredService<OperatorConfigs>().ForAllAsync(operators, cancellationToken);

        var venues = new List<BackedUpVenue>();
        foreach (var config in configs)
        {
            var stored = new Dictionary<string, string>();
            foreach (var slot in Slots)
            {
                if (await secrets.GetAsync(SecretNames.OperatorSecret(config.Operator, slot), cancellationToken) is { } value)
                {
                    stored[slot] = value;
                }
            }

            venues.Add(new BackedUpVenue(
                config.Operator, config.Enabled, config.Currency?.Code, (int)config.PollInterval.TotalSeconds,
                config.LiveFeedEnabled, stored));
        }

        return venues;
    }

    private static async Task RestoreVenuesAsync(
        IServiceProvider services, ISecretStore secrets, IReadOnlyList<BackedUpVenue>? venues, CancellationToken cancellationToken)
    {
        if (venues is null)
        {
            return;
        }

        var registry = services.GetRequiredService<IOperatorRegistry>();
        var configs = services.GetRequiredService<OperatorConfigs>();
        foreach (var venue in venues)
        {
            foreach (var (slot, value) in venue.Secrets)
            {
                await secrets.SetAsync(SecretNames.OperatorSecret(venue.Operator, slot), value, cancellationToken);
            }

            // A venue this build does not know: keep its credentials, skip the config it has nothing to apply to.
            if (registry.All.FirstOrDefault(o => o.Id == venue.Operator) is not { } op)
            {
                continue;
            }

            var config = await configs.ForAsync(op, cancellationToken);
            if (venue.Enabled)
            {
                config.Enable();
            }
            else
            {
                config.Disable();
            }

            if (venue.Currency is { } code)
            {
                config.DetectCurrency(Currency.FromCode(code));
            }

            config.PollEvery(TimeSpan.FromSeconds(venue.PollIntervalSeconds));
            if (venue.LiveFeedEnabled)
            {
                config.EnableLiveFeed();
            }
            else
            {
                config.DisableLiveFeed();
            }

            await configs.SaveAsync(config, cancellationToken);
        }
    }

    private static async Task SetIfPresent(ISecretStore secrets, string name, string? value, CancellationToken cancellationToken)
    {
        if (value is not null)
        {
            await secrets.SetAsync(name, value, cancellationToken);
        }
    }

    private static IReadOnlyList<BackedUpProfile> Restored(byte[] plaintext) =>
        JsonSerializer.Deserialize<BackupPayload>(plaintext)?.Profiles
            ?? throw new InvalidOperationException(CorruptOrWrongPassphrase);

    private static byte[] Encrypt(byte[] plaintext, string passphrase)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(DeriveKey(passphrase, salt), TagSize))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag);
        }

        var output = new byte[HeaderSize + ciphertext.Length];
        output[0] = Version;
        salt.CopyTo(output, 1);
        nonce.CopyTo(output, 1 + SaltSize);
        tag.CopyTo(output, 1 + SaltSize + NonceSize);
        ciphertext.CopyTo(output, HeaderSize);
        return output;
    }

    private static byte[] Decrypt(byte[] backup, string passphrase)
    {
        if (backup.Length < HeaderSize)
        {
            throw new InvalidOperationException(CorruptOrWrongPassphrase);
        }

        if (backup[0] != Version)
        {
            throw new InvalidOperationException(backup[0] < Version
                ? "This backup was made by an older version of SkinAuto and can't be imported."
                : "This backup was made by a newer version of SkinAuto. Update SkinAuto, then import it again.");
        }

        var salt = backup.AsSpan(1, SaltSize);
        var nonce = backup.AsSpan(1 + SaltSize, NonceSize);
        var tag = backup.AsSpan(1 + SaltSize + NonceSize, TagSize);
        var ciphertext = backup.AsSpan(HeaderSize);
        var plaintext = new byte[ciphertext.Length];
        try
        {
            using var aes = new AesGcm(DeriveKey(passphrase, salt), TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException(CorruptOrWrongPassphrase);
        }

        return plaintext;
    }

    private static byte[] DeriveKey(string passphrase, ReadOnlySpan<byte> salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), salt, Iterations, HashAlgorithmName.SHA256, KeySize);

    private sealed record BackupPayload(IReadOnlyList<BackedUpProfile> Profiles);

    private sealed record BackedUpProfile(
        string Name,
        BackedUpSteam? Steam,
        IReadOnlyList<BackedUpVenue> Venues,
        IReadOnlyList<BuyItemSnapshot> BuyItems,
        IReadOnlyList<SellItemSnapshot> SellItems,
        DateTimeOffset? SteamConsentAcceptedAt = null)
    {
        public bool IsEmpty =>
            Steam is null && Venues.All(v => v.Secrets.Count == 0) && BuyItems.Count == 0 && SellItems.Count == 0;
    }

    private sealed record BackedUpSteam(
        ulong? SteamId,
        string? SharedSecret,
        string? IdentitySecret,
        string? DeviceId,
        string? RevocationCode,
        string? MobileRefreshToken)
    {
        public bool IsEmpty =>
            SharedSecret is null && IdentitySecret is null && DeviceId is null && RevocationCode is null
            && MobileRefreshToken is null;
    }

    private sealed record BackedUpVenue(
        OperatorId Operator,
        bool Enabled,
        string? Currency,
        int PollIntervalSeconds,
        bool LiveFeedEnabled,
        IReadOnlyDictionary<string, string> Secrets);
}