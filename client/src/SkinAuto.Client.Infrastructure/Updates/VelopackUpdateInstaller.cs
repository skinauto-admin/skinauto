using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Updates;
using Velopack;
using Velopack.Sources;

namespace SkinAuto.Client.Infrastructure.Updates;

internal sealed class VelopackUpdateInstaller(IOptions<UpdateOptions> options, ILogger<VelopackUpdateInstaller> logger) : IUpdateInstaller
{
    private readonly GithubSource? _source = string.IsNullOrWhiteSpace(options.Value.GitHubRepo)
        ? null
        : new GithubSource(options.Value.GitHubRepo, accessToken: null, prerelease: options.Value.Prerelease);

    public async Task<AvailableUpdate?> TryStageLatestAsync(CancellationToken cancellationToken = default)
    {
        if (Manager() is not { } manager)
        {
            return null;
        }

        try
        {
            var updates = await manager.CheckForUpdatesAsync();
            if (updates is null)
            {
                return null;
            }

            var available = new AvailableUpdate(updates.TargetFullRelease.Version.ToString(), updates.TargetFullRelease.NotesMarkdown);
            if (!Pending.AlreadyDownloaded(updates))
            {
                await manager.DownloadUpdatesAsync(updates, cancelToken: cancellationToken);
                Pending.Set(updates);
                logger.StagingUpdate(available.Version);
            }

            return available;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.UpdateApplyFailed(e);
            return null;
        }
    }

    private UpdateManager? Manager() =>
        _source is not null && new UpdateManager(_source) is { IsInstalled: true } manager ? manager : null;

    public async Task<bool> TryApplyAndRestartAsync(CancellationToken cancellationToken = default)
    {
        if (Manager() is not { } manager)
        {
            return false;
        }

        try
        {
            var updates = await manager.CheckForUpdatesAsync();
            if (updates is null)
            {
                return false;
            }

            await manager.DownloadUpdatesAsync(updates, cancelToken: cancellationToken);
            Pending.ClaimApply();
            logger.ApplyingUpdate(updates.TargetFullRelease.Version.ToString());
            manager.ApplyUpdatesAndRestart(updates);
            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Pending.ReleaseApply();
            logger.UpdateApplyFailed(e);
            return false;
        }
    }

    public void ApplyPendingOnExit()
    {
        if (Pending.TakeForExit() is not { } pending)
        {
            return;
        }

        try
        {
            if (Manager() is not { } manager)
            {
                return;
            }

            logger.ApplyingOnExit(pending.TargetFullRelease.Version.ToString());
            manager.WaitExitThenApplyUpdates(pending, silent: true, restart: false);
        }
        catch (Exception e)
        {
            logger.UpdateApplyFailed(e);
        }
    }

    private static class Pending
    {
        private static readonly Lock Gate = new();
        private static UpdateInfo? _update;
        private static bool _applying;

        public static bool AlreadyDownloaded(UpdateInfo updates)
        {
            lock (Gate)
            {
                return _update?.TargetFullRelease.Version == updates.TargetFullRelease.Version;
            }
        }

        public static void Set(UpdateInfo updates)
        {
            lock (Gate)
            {
                _update = updates;
            }
        }

        public static void ClaimApply()
        {
            lock (Gate)
            {
                _applying = true;
            }
        }

        public static void ReleaseApply()
        {
            lock (Gate)
            {
                _applying = false;
            }
        }

        public static UpdateInfo? TakeForExit()
        {
            lock (Gate)
            {
                return _applying ? null : _update;
            }
        }
    }
}