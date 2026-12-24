using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using System.Globalization;

namespace SkinAuto.Client.Application.Sending;

public sealed class TradeNotifier(
    IDesktopNotifier notifier, ISteamConfirmations confirmations, ISettingsStore settings, ProfileLabel label, ILogger<TradeNotifier> logger)
{
    public Task SoldAsync(OperatorId venue, string marketHashName, decimal price, CancellationToken cancellationToken = default) =>
        NotifyAsync(
            venue,
            "Item sold",
            string.Create(CultureInfo.InvariantCulture, $"{marketHashName} sold for {price:0.00}."),
            "Approve the Steam trade on your phone to deliver it.",
            cancellationToken);

    public Task PurchasedAsync(OperatorId venue, string marketHashName, decimal price, CancellationToken cancellationToken = default) =>
        NotifyAsync(
            venue,
            "Item bought",
            string.Create(CultureInfo.InvariantCulture, $"{marketHashName} bought for {price:0.00}."),
            "Accept the incoming Steam trade offer to receive it.",
            cancellationToken);

    public async Task HeldForReviewAsync(ConfirmationKind kind, CancellationToken cancellationToken = default)
    {
        if (!await EnabledAsync(cancellationToken))
        {
            return;
        }

        notifier.Notify(
            await TitleAsync("Approval needed", cancellationToken),
            kind == ConfirmationKind.Market
                ? "A Community Market confirmation is waiting for your approval in SkinAuto."
                : "A Steam trade didn't match a bot trade and is waiting for your review in SkinAuto.");
    }

    // Not routed through NotifyAsync: auto-confirm does not apply. The delivery already failed, so the only
    // useful sentence is that the user has to hand the item over themselves before the venue's timer runs out.
    public async Task DeliveryFailedAsync(string? error, CancellationToken cancellationToken = default)
    {
        if (!await EnabledAsync(cancellationToken))
        {
            return;
        }

        notifier.Notify(
            await TitleAsync("Delivery failed", cancellationToken),
            $"A sold item couldn't be sent to its buyer{(error is { Length: > 0 } ? $": {error}" : ".")} Deliver it on the market site before the sale expires.");
    }

    private async Task<bool> EnabledAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).NotificationsEnabled;

    // A trade the app confirms itself needs nothing from the user, so only a manual one is worth interrupting them for.
    // Nor does a Steam Market one: it settles in the wallet and the inventory, with no trade offer or phone approval.
    // Best-effort, because it rides on the trading pass that just recorded the trade - a notification that cannot be
    // built must not fail that pass.
    private async Task NotifyAsync(OperatorId venue, string title, string body, string action, CancellationToken cancellationToken)
    {
        if (venue == OperatorId.Steam)
        {
            return;
        }

        try
        {
            if (!await EnabledAsync(cancellationToken) || await IsAutoConfirmingAsync(cancellationToken))
            {
                return;
            }

            notifier.Notify(await TitleAsync(title, cancellationToken), $"{body} {action}");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.NotifyFailed(title, e);
        }
    }

    private async Task<string> TitleAsync(string title, CancellationToken cancellationToken) =>
        await label.CurrentAsync(cancellationToken) is { } profile ? $"{title} · {profile}" : title;

    private async Task<bool> IsAutoConfirmingAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await confirmations.IsReadyAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return false;
        }
    }
}