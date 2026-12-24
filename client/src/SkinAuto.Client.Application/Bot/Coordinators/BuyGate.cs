namespace SkinAuto.Client.Application.Bot.Coordinators;

// The live feed and the snipe sweep run at the same time and can both see the last copy a rule wants. Serialising the
// buy itself, per profile, lets the second one re-read the rule and find nothing left to buy.
// Not IDisposable: each scope that resolves a per-profile service would dispose the shared instance with itself.
public sealed class BuyGate
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        return new Release(_gate);
    }

    private sealed class Release(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }
}