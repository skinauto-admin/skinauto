using System.Globalization;

namespace SkinAuto.Client.Smoke.Tests;

// The run's only account input, and its spending limit. Both come from the environment so that nothing about a real account
// is ever committed: the pipeline holds the backup as a secret and this suite never learns anything else about it.
public static class SmokeSettings
{
    public const string BackupVariable = "SKINAUTO_SMOKE_BACKUP_BASE64";
    public const string BackupPathVariable = "SKINAUTO_SMOKE_BACKUP_PATH";
    public const string PassphraseVariable = "SKINAUTO_SMOKE_BACKUP_PASSPHRASE";
    public const string SpendCapVariable = "SKINAUTO_SMOKE_SPEND_CAP";

    // A device backup is encrypted with a passphrase, so the bytes alone cannot restore an account. Without it the import
    // endpoint throws inside key derivation and answers 500.
    public static string? Passphrase() => Environment.GetEnvironmentVariable(PassphraseVariable);

    public static byte[]? Backup()
    {
        var encoded = Environment.GetEnvironmentVariable(BackupVariable);
        if (!string.IsNullOrWhiteSpace(encoded))
        {
            return Convert.FromBase64String(encoded.Trim());
        }

        // A local path is the developer's route; the pipeline uses base64 because a secret cannot be a file. Same bytes.
        var path = Environment.GetEnvironmentVariable(BackupPathVariable);
        return string.IsNullOrWhiteSpace(path) ? null : File.ReadAllBytes(path.Trim('"'));
    }

    // No default: a suite that spends real money must be told how much it may spend, in the account's own currency. An
    // unset cap is a configuration mistake, not a licence to spend whatever the cheapest item happens to cost.
    public const string ItemVariable = "SKINAUTO_SMOKE_ITEM";
    public const string ConfirmVariable = "SKINAUTO_SMOKE_CONFIRM";

    // No default on purpose: naming a skin here would rot the moment that skin leaves the account. Unset, a stage takes
    // whatever the account owns; set, it prefers a match and still falls back rather than failing.
    public static string? PreferredItem() => Environment.GetEnvironmentVariable(ItemVariable);

    // An exact CS2 market hash name for the market.com buy stage to buy instead of a copy of something owned. Owning an
    // item says nothing about whether its cheapest sellers actually send: at $0.03 they often let the 5-minute window lapse.
    public const string TmBuyItemVariable = "SKINAUTO_SMOKE_BUY_ITEM";

    public static string? TmBuyItem() =>
        Environment.GetEnvironmentVariable(TmBuyItemVariable) is { Length: > 0 } name ? name.Trim() : null;

    // Deliberately self-expiring. [Explicit] stops a full run, but it cannot stop a click in a test explorer that inherited
    // a spend cap someone exported days ago - and that click trades real money. Requiring today's UTC date means a variable
    // left behind in an IDE stops working tomorrow, while a pipeline sets it in one line.
    public static bool Confirmed() =>
        Environment.GetEnvironmentVariable(ConfirmVariable) == DateTime.UtcNow.ToString("yyyy-MM-dd");

    public static decimal? SpendCap() =>
        decimal.TryParse(Environment.GetEnvironmentVariable(SpendCapVariable), NumberStyles.Number, CultureInfo.InvariantCulture, out var cap) && cap > 0 ? cap : null;

    // Per venue because each is priced in its own currency - Steam in the wallet's (UAH), market.com in USD - so one number
    // cannot mean the same thing on both. The sell stage lists at the lowest ask to sell fast, so this is what stops it
    // dumping a valuable item; the defaults keep a run to throwaway skins unless a higher ceiling is asked for.
    public static string MaxItemPriceVariable(string venue) => $"SKINAUTO_SMOKE_MAX_ITEM_PRICE_{venue.ToUpperInvariant()}";

    public static decimal MaxItemPrice(string venue)
    {
        if (decimal.TryParse(Environment.GetEnvironmentVariable(MaxItemPriceVariable(venue)), NumberStyles.Number, CultureInfo.InvariantCulture, out var max) && max > 0)
        {
            return max;
        }

        return string.Equals(venue, "Steam", StringComparison.OrdinalIgnoreCase) ? 10m : 0.3m;
    }
}