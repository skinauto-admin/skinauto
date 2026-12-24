namespace SkinAuto.Client.Application.Sending;

// Purchases whose delivery needs nothing more from us: accepted, refused, timed out, or not delivered by an offer at all.
// None of those changes back, so remembering them saves a venue call per purchase every pass for the rest of the window.
public sealed class SettledPurchases
{
    private readonly Lock _gate = new();

    private readonly HashSet<string> _settled = [];

    public void Settle(string reference)
    {
        lock (_gate)
        {
            _settled.Add(reference);
        }
    }

    public bool IsSettled(string reference)
    {
        lock (_gate)
        {
            return _settled.Contains(reference);
        }
    }
}