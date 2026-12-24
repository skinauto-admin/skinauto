namespace SkinAuto.Client.Application.Startup;

// The startup checks that need the network - the update gate, each venue's currency, the sweep for orders a hard-killed
// session left behind - run after the window opens, since on a slow market they took a minute or more before it.
// Trading must still not begin ahead of them, so starting the bot waits here.
public sealed class StartupChecks
{
    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Finish() => _done.TrySetResult();

    public Task WaitAsync(CancellationToken cancellationToken = default) => _done.Task.WaitAsync(cancellationToken);
}