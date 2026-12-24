using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Infrastructure.Steam.Auth;
using System.Globalization;

namespace SkinAuto.Client.Infrastructure.Steam;

// Steam mobileconf surface: signs getlist/ajaxop with identity_secret + server time (tag "list"/"allow") and the
// mobile session cookie. Confirmation of WHICH trades to allow is the coordinator's job — this only lists/sends.
internal sealed class SteamConfirmations(
    ISteamSessionManager session,
    ISecretStore secrets,
    ClientDbContext db,
    SteamCommunityClient community,
    SteamAuthClient auth,
    ILogger<SteamConfirmations> logger) : ISteamConfirmations
{
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken = default)
    {
        // Auto-confirm stays paused until the user has saved the revocation code + device backup: losing an
        // un-backed-up authenticator can lock the account out of trading, so we never trade unattended before then.
        var authenticator = await db.SteamAuthenticators.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (authenticator is not { Linked: true, BackupsAcknowledged: true })
        {
            return false;
        }

        if (await session.GetAccessTokenAsync(cancellationToken) is null)
        {
            return false;
        }

        return await secrets.ContainsAsync(SecretNames.SteamIdentitySecret, cancellationToken)
            && await secrets.ContainsAsync(SecretNames.SteamDeviceId, cancellationToken);
    }

    public async Task<IReadOnlyList<PendingConfirmation>?> FetchPendingAsync(CancellationToken cancellationToken = default)
    {
        if (await ContextAsync(cancellationToken) is not { } ctx)
        {
            logger.NoSession();
            return null;
        }

        var response = await ListAsync(community, auth, ctx.SteamId, ctx.AccessToken, ctx.IdentitySecret, ctx.DeviceId, cancellationToken);

        // Null, not empty: callers retire rows that stop appearing. Not a throw either - that stalls the poll worker.
        if (!response.Success)
        {
            logger.ListRejected();
            return null;
        }

        var entries = (response.Conf ?? []).ToList();
        if (entries.Count == 0)
        {
            logger.ListedNone();
        }
        else
        {
            // creator_id, not just the type: it is the id the coordinator matches a trade offer on, so pairing the two
            // here is what lets a support log tell a wrong-id mismatch from a confirmation that never arrived.
            logger.Listed(entries.Count, string.Join(", ", entries.Select(c => $"{c.Type.ToString(CultureInfo.InvariantCulture)}:{c.CreatorId}")));
        }

        return [.. entries
            .Where(c => !string.IsNullOrEmpty(c.Id) && !string.IsNullOrEmpty(c.CreatorId))
            .Select(c => new PendingConfirmation(
                c.Id!,
                c.Type.ToString(CultureInfo.InvariantCulture),
                c.CreatorId!,
                c.Nonce ?? string.Empty,
                string.IsNullOrWhiteSpace(c.Headline) ? null : c.Headline,
                c.Summary is { Count: > 0 } ? c.Summary : null,
                string.IsNullOrWhiteSpace(c.Icon) ? null : c.Icon,
                c.CreationTime > 0 ? DateTimeOffset.FromUnixTimeSeconds(c.CreationTime) : null))];
    }

    public Task<bool> ConfirmAsync(PendingConfirmation confirmation, CancellationToken cancellationToken = default) =>
        SendOpAsync("allow", confirmation, cancellationToken);

    public Task<bool> DenyAsync(PendingConfirmation confirmation, CancellationToken cancellationToken = default) =>
        SendOpAsync("cancel", confirmation, cancellationToken);

    // Shared with the .maFile import, which has to prove an identity secret it hasn't stored yet.
    internal static async Task<ConfListResponse> ListAsync(
        SteamCommunityClient community, SteamAuthClient auth, ulong steamId, string accessToken, string identitySecret, string deviceId,
        CancellationToken cancellationToken)
    {
        var time = await auth.QueryTimeAsync(cancellationToken);
        var hash = SteamGuard.GenerateConfirmationHash(identitySecret, time, "list");
        return await community.Api.GetConfirmationsAsync(
            Cookie(steamId, accessToken), deviceId, steamId.ToString(CultureInfo.InvariantCulture), hash, time, "react", "list", cancellationToken);
    }

    private async Task<bool> SendOpAsync(string op, PendingConfirmation confirmation, CancellationToken cancellationToken)
    {
        if (await ContextAsync(cancellationToken) is not { } ctx)
        {
            return false;
        }

        var time = await auth.QueryTimeAsync(cancellationToken);
        var hash = SteamGuard.GenerateConfirmationHash(ctx.IdentitySecret, time, op);
        var response = await community.Api.SendConfirmationOpAsync(
            Cookie(ctx.SteamId, ctx.AccessToken), op, ctx.DeviceId, ctx.SteamId.ToString(CultureInfo.InvariantCulture), hash, time, "react", op,
            confirmation.Id, confirmation.Nonce, cancellationToken);

        return response.Success;
    }

    private async Task<ConfContext?> ContextAsync(CancellationToken cancellationToken)
    {
        if (await session.GetAccessTokenAsync(cancellationToken) is not { } accessToken
            || await session.GetSteamIdAsync(cancellationToken) is not { } steamId
            || await secrets.GetAsync(SecretNames.SteamIdentitySecret, cancellationToken) is not { } identity
            || await secrets.GetAsync(SecretNames.SteamDeviceId, cancellationToken) is not { } device)
        {
            return null;
        }

        return new ConfContext(steamId, accessToken, identity, device);
    }

    // steamLoginSecure carries the mobile session; mobileClient marks it as the app. sessionid is required but its
    // value is not validated for mobileconf, so a fresh random one suffices.
    private static string Cookie(ulong steamId, string accessToken) =>
        $"mobileClient=android; sessionid={Guid.NewGuid():N}; steamLoginSecure={steamId}%7C%7C{Uri.EscapeDataString(accessToken)}";

    private sealed record ConfContext(ulong SteamId, string AccessToken, string IdentitySecret, string DeviceId);
}