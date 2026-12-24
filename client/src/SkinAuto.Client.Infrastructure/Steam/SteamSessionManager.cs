using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Steam.Auth;

namespace SkinAuto.Client.Infrastructure.Steam;

internal sealed class SteamSessionManager(IServiceScopeFactory scopeFactory, ILogger<SteamSessionManager> logger) : ISteamSessionManager
{
    // Renew a little before the JWT expiry to avoid racing a mid-request expiry.
    private static readonly TimeSpan RenewMargin = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _expiresAt;
    private ulong _steamId;

    public async Task<bool> HasSessionAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISecretStore>()
            .ContainsAsync(SecretNames.SteamMobileRefreshToken, cancellationToken);
    }

    public async Task<ulong?> GetSteamIdAsync(CancellationToken cancellationToken = default)
    {
        if (_steamId != 0)
        {
            return _steamId;
        }

        var refreshToken = await RefreshTokenAsync(cancellationToken);
        if (refreshToken is null)
        {
            return null;
        }

        _steamId = SteamAuthClient.SteamIdFromJwt(refreshToken);
        return _steamId;
    }

    public void Invalidate()
    {
        // Drop the cached SteamId too: after a backup import (or a dead session) the stored refresh token may belong
        // to a different account, so the id must be re-derived from it rather than served stale.
        _accessToken = null;
        _expiresAt = default;
        _steamId = 0;
    }

    public async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (_accessToken is { } cached && DateTimeOffset.UtcNow < _expiresAt)
        {
            return cached;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_accessToken is { } fresh && DateTimeOffset.UtcNow < _expiresAt)
            {
                return fresh;
            }

            var refreshToken = await RefreshTokenAsync(cancellationToken);
            if (refreshToken is null)
            {
                Invalidate();
                return null;
            }

            var steamId = SteamAuthClient.SteamIdFromJwt(refreshToken);
            try
            {
                using var scope = scopeFactory.CreateScope();
                var client = scope.ServiceProvider.GetRequiredService<SteamAuthClient>();
                var (accessToken, rotatedRefreshToken) = await client.RenewAsync(steamId, refreshToken, rotate: false, cancellationToken);
                if (rotatedRefreshToken is not null)
                {
                    await StoreRefreshTokenAsync(rotatedRefreshToken, cancellationToken);
                }

                CacheAccessToken(steamId, accessToken);
                return accessToken;
            }
            catch (SteamAuthException e)
            {
                logger.LogWarning(e, "Steam mobile refresh_token no longer valid; session paused.");
                Invalidate();
                return null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StoreSessionAsync(ulong steamId, string refreshToken, string accessToken, CancellationToken cancellationToken = default)
    {
        await StoreRefreshTokenAsync(refreshToken, cancellationToken);
        CacheAccessToken(steamId, accessToken);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISecretStore>()
            .RemoveAsync(SecretNames.SteamMobileRefreshToken, cancellationToken);
        _steamId = 0;
        Invalidate();
    }

    private void CacheAccessToken(ulong steamId, string accessToken)
    {
        _steamId = steamId;
        _accessToken = accessToken;
        _expiresAt = DateTimeOffset.FromUnixTimeSeconds(SteamAuthClient.ExpiryFromJwt(accessToken)) - RenewMargin;
    }

    private async Task<string?> RefreshTokenAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISecretStore>()
            .GetAsync(SecretNames.SteamMobileRefreshToken, cancellationToken);
    }

    private async Task StoreRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISecretStore>()
            .SetAsync(SecretNames.SteamMobileRefreshToken, refreshToken, cancellationToken);
    }
}