using System.Net;
using System.Text.Json;

namespace SkinAuto.Client.Smoke.Tests;

// Everything a stage creates on a real account is recorded here and removed in teardown, whether the run passed, failed or
// was cancelled. A leaked resting order is the worst outcome this suite can produce - it keeps bidding with real money after
// the pipeline has gone green - so a leak fails the run even when every stage passed.
public sealed class SmokeLedger(SmokeHost host)
{
    private readonly List<Guid> _buyItems = [];
    private readonly List<Guid> _sellItems = [];
    private readonly List<string> _leaks = [];
    private readonly List<string> _spent = [];

    public void TrackBuyItem(Guid id) => _buyItems.Add(id);

    public void TrackSellItem(Guid id) => _sellItems.Add(id);

    // A candidate the stage passed over is removed at once rather than in teardown, so it is never live when selling starts.
    public async Task RemoveSellItemAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await DeleteAsync($"/api/selling/{id}", cancellationToken);
        _sellItems.Remove(id);
    }

    // A fill cannot be undone. It is reported rather than cleaned up, so the run's summary states what the account actually
    // paid instead of implying the suite was free.
    public void RecordSpend(string what, decimal price) => _spent.Add($"{what} at {price}");

    // A sale is as irreversible as a fill, so it goes in the same report.
    public void RecordSale(string what, decimal price) => _spent.Add($"sold {what} at {price}");

    public IReadOnlyList<string> Leaks => _leaks;

    public IReadOnlyList<string> Spent => _spent;

    public async Task CleanUpAsync(CancellationToken cancellationToken = default)
    {
        // The buy list goes first and then the bot is given one more pass: removing an item makes its resting order stale,
        // and cancelling a stale order is something the coordinator already does. Using the product's own mechanism beats a
        // second cancellation path in test code that could drift from it.
        foreach (var id in _buyItems)
        {
            await DeleteAsync($"/api/buying/{id}", cancellationToken);
        }

        foreach (var id in _sellItems)
        {
            await DeleteAsync($"/api/selling/{id}", cancellationToken);
        }

        if (_buyItems.Count > 0 || _sellItems.Count > 0)
        {
            await SettleAsync(cancellationToken);
        }

        await ReportRestingAsync(cancellationToken);
    }

    private async Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await host.Client.DeleteAsync(path, cancellationToken);
            // Already gone is clean: the dry-run stage clears its own lists before switching dry run off.
            if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            {
                _leaks.Add($"DELETE {path} answered {(int)response.StatusCode}");
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            _leaks.Add($"DELETE {path} threw {e.GetType().Name}");
        }
    }

    // One more coordinator pass, then stop both sides. Without the pass a cancelled watch item can leave its order resting.
    private async Task SettleAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken);
        using var buying = await host.PostAsync("/api/bot/buying/stop", cancellationToken);
        using var selling = await host.PostAsync("/api/bot/selling/stop", cancellationToken);
    }

    // The venues are asked what is still resting, rather than trusting that the deletes worked.
    private async Task ReportRestingAsync(CancellationToken cancellationToken)
    {
        foreach (var path in new[] { "/api/buying", "/api/selling" })
        {
            try
            {
                var remaining = await host.GetJsonAsync(path, cancellationToken);
                foreach (var row in remaining.EnumerateArray())
                {
                    if (row.TryGetProperty("id", out var id) && Tracked(id))
                    {
                        _leaks.Add($"{path} still holds {id.GetString()}");
                    }
                }
            }
            catch (Exception e) when (e is InvalidOperationException or HttpRequestException)
            {
                _leaks.Add($"could not confirm {path} is clean: {e.Message}");
            }
        }
    }

    private bool Tracked(JsonElement id) =>
        Guid.TryParse(id.GetString(), out var parsed) && (_buyItems.Contains(parsed) || _sellItems.Contains(parsed));
}