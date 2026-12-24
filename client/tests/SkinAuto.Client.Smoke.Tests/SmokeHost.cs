using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SkinAuto.Client.Smoke.Tests;

// Starts the real client as its own process, headless, against a throwaway data directory, and talks to it over the local
// API. A child process rather than an in-process host because the thing under test is the shipped app: its startup, its
// migrations, its workers. Development is chosen deliberately - there the Shell serves the API only, so no built frontend
// is needed.
public sealed class SmokeHost : IAsyncDisposable
{
    private const string DevelopmentPort = "5179";

    private readonly Process _process;
    private readonly string _dataDirectory;

    public HttpClient Client { get; }

    // Set when a run fails: the client's own log is the only place the reason for a 500 is written, and it lives in here.
    public bool KeepDataDirectory { get; set; }

    private SmokeHost(Process process, HttpClient client, string dataDirectory)
    {
        _process = process;
        Client = client;
        _dataDirectory = dataDirectory;
    }

    public static async Task<SmokeHost> StartAsync(CancellationToken cancellationToken = default)
    {
        var secret = Guid.NewGuid().ToString("N");
        var dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-smoke-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dataDirectory);

        var shell = ShellProject();
        var start = new ProcessStartInfo("dotnet", $"run --project \"{shell}\" -c Debug --no-launch-profile")
        {
            WorkingDirectory = Path.GetDirectoryName(shell)!,
            // Not redirected on purpose: `dotnet run` writes enough build output to fill a pipe, and a full pipe blocks the
            // child forever, which looks exactly like a startup that never finished. Inheriting puts it in the run's log.
            UseShellExecute = false
        };
        start.Environment["SKINAUTO_HEADLESS"] = "1";
        start.Environment["SKINAUTO_LOCAL_SECRET"] = secret;
        start.Environment["DataDirectory"] = dataDirectory;
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        // The launch profile is skipped, and that is what normally pins the loopback port, so the URL is stated here instead.
        start.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{DevelopmentPort}";

        var process = Process.Start(start) ?? throw new InvalidOperationException("The client shell did not start.");
        // Attached while `dotnet run` is still building, before it spawns the Shell, so the Shell is born inside the job.
        KillOnExitJob.Attach(process);
        var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{DevelopmentPort}") };
        client.DefaultRequestHeaders.Add("X-Local-Secret", secret);

        var host = new SmokeHost(process, client, dataDirectory);
        await host.WaitUntilAnsweringAsync(cancellationToken);
        return host;
    }

    // Restores a real account: both venues' keys, the Steam session, and the authenticator that answers Steam's sell
    // confirmations. Reachable with only the shared secret, which is what makes an unattended run possible at all.
    public async Task RestoreAsync(byte[] backup, CancellationToken cancellationToken = default)
    {
        // The endpoint takes the backup as base64 inside JSON, not as a file upload - measured, after a multipart guess
        // answered 415.
        var response = await Client.PostAsJsonAsync(
            "/api/backup/import",
            new { backup = Convert.ToBase64String(backup), passphrase = SmokeSettings.Passphrase() },
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Restoring the backup failed with {(int)response.StatusCode}: {body}");
        }
    }

    // The backup restores the account's real buy and sell lists, and starting the bot would act on every one of them at
    // whatever prices they carry - money this suite's cap never sees. Clearing them first means the only thing the
    // coordinators can act on is what a stage created, so "buy the cheapest item and sell the cheapest one" is the whole
    // exposure rather than the floor of it.
    public async Task ClearTradingListsAsync(CancellationToken cancellationToken = default)
    {
        foreach (var path in new[] { "/api/buying", "/api/selling" })
        {
            using var response = await Client.DeleteAsync(path, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"Could not clear {path} ({(int)response.StatusCode}); refusing to trade against a list this run did not build.");
            }
        }
    }

    // A restored backup does not carry the Steam trading acknowledgement, and without it the venue stays switched off and is
    // never asked for a currency - which is what the buy stage's refusal was really about. Accepting it is a deliberate act in
    // the product, and it is deliberate here too: this suite trades on the Steam Market, which is what the acknowledgement is
    // about.
    public async Task AcceptSteamTradingTermsAsync(CancellationToken cancellationToken = default)
    {
        foreach (var body in new object?[] { new { accepted = true }, null })
        {
            using var response = body is null
                ? await Client.PutAsync("/api/operators/steam/consent", null, cancellationToken)
                : await Client.PutAsJsonAsync("/api/operators/steam/consent", body, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            await TestContext.Out.WriteLineAsync(
                $"consent attempt answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }
    }

    // Startup ran against an empty data directory, so currency detection found no account and cached that; the import then
    // brought one in without re-triggering it. A short bot pass is what asks each venue for its balance again. Safe only
    // because the trading lists are cleared first: an empty list gives the pass nothing to bid on.
    public async Task DetectVenueCurrenciesAsync(CancellationToken cancellationToken = default)
    {
        using var started = await Client.PostAsync("/api/bot/buying/start", null, cancellationToken);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(60);
        try
        {
            while (DateTimeOffset.UtcNow < deadline)
            {
                var operators = await GetJsonAsync("/api/operators", cancellationToken);
                foreach (var venue in operators.EnumerateArray())
                {
                    if (venue.TryGetProperty("minPrice", out var minPrice)
                        && minPrice.ValueKind == JsonValueKind.Number
                        && minPrice.GetDecimal() > 0m)
                    {
                        await TestContext.Out.WriteLineAsync($"currency detected for {venue.GetProperty("id").GetString()}");
                        return;
                    }
                }

                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            }
        }
        finally
        {
            using var stopped = await Client.PostAsync("/api/bot/buying/stop", null, cancellationToken);
        }
    }

    // Non-main activity - a listing placed, a price changed - is only written to the activity log when verbose logging is
    // on. The sell stage asserts the listing shows up there, so the run turns it on rather than reading a log the product
    // is deliberately keeping quiet by default.
    public async Task EnableVerboseActivityAsync(CancellationToken cancellationToken = default)
    {
        // Read, change two flags, write back: the PUT replaces the whole object and requires every field, so a hand-built
        // body broke the run the day keepRunningOnClose was added. Round-tripping the product's own view keeps up with it.
        var settings = JsonNode.Parse((await GetJsonAsync("/api/settings", cancellationToken)).GetRawText())!.AsObject();
        settings["verboseActivity"] = true;
        settings["notificationsEnabled"] = false;
        using var response = await Client.PutAsJsonAsync("/api/settings", settings, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Enabling verbose activity failed with {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }
    }

    // The activity log is the product's own account of what it did, and the only record the user reads. A row is matched by
    // venue, item, status and time rather than by counting: the endpoint answers only the latest 50, so on an account with
    // history a count never moves.
    public async Task<bool> WaitForActivityAsync(
        string venue, string marketHashName, string status, DateTimeOffset since, TimeSpan within, CancellationToken cancellationToken = default)
    {
        var deadline = DateTimeOffset.UtcNow + within;
        while (true)
        {
            foreach (var row in (await GetJsonAsync("/api/bot/purchases", cancellationToken)).EnumerateArray())
            {
                if (row.GetProperty("status").GetString() == status
                    && string.Equals(row.GetProperty("operator").GetString(), venue, StringComparison.OrdinalIgnoreCase)
                    && row.GetProperty("marketHashName").GetString() == marketHashName
                    && row.GetProperty("timestamp").GetDateTimeOffset() >= since)
                {
                    await TestContext.Out.WriteLineAsync($"{venue} activity: {status} {marketHashName} at {row.GetProperty("price")}");
                    return true;
                }
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                return false;
            }

            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
        }
    }

    public async Task<JsonElement> GetJsonAsync(string path, CancellationToken cancellationToken = default)
    {
        var response = await Client.GetAsync(path, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"GET {path} answered {(int)response.StatusCode}: {body}");
        }

        return JsonDocument.Parse(body).RootElement.Clone();
    }

    public Task<HttpResponseMessage> PostAsync<T>(string path, T body, CancellationToken cancellationToken = default) =>
        Client.PostAsJsonAsync(path, body, cancellationToken);

    public Task<HttpResponseMessage> PostAsync(string path, CancellationToken cancellationToken = default) =>
        Client.PostAsync(path, null, cancellationToken);

    private async Task WaitUntilAnsweringAsync(CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddMinutes(3);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (_process.HasExited)
            {
                // Exit 0 without ever listening is the single-instance mutex: Program returns silently when another copy of
                // the client already holds it. Naming it beats the three-minute timeout it used to look like.
                throw new InvalidOperationException(_process.ExitCode == 0
                    ? "The client shell exited immediately: another copy is already running and holds the single-instance mutex. Close SkinAuto (and any orphaned SkinAuto.Client.Shell) and run again."
                    : $"The client shell exited with {_process.ExitCode}; see its output above.");
            }

            try
            {
                using var probe = await Client.GetAsync("/api/update", cancellationToken);
                if (probe.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // Not listening yet. The first launch also restores packages and runs migrations, hence the long deadline.
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        throw new TimeoutException("The client shell never answered /api/update; see its output above.");
    }

    private static string ShellProject()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "client", "src", "SkinAuto.Client.Shell", "SkinAuto.Client.Shell.csproj");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not find the client shell project above the test assembly.");
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }

        _process.Dispose();
        if (KeepDataDirectory)
        {
            await TestContext.Out.WriteLineAsync($"kept for diagnosis: {_dataDirectory}");
            return;
        }

        try
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
        catch (IOException)
        {
            // A log or the database may still be held for a moment after the kill; the temp directory is not worth failing over.
        }
    }
}