using SkinAuto.Client.Smoke.Tests;

// Outside SkinAuto.Client.Smoke.Tests on purpose: NUnit runs a namespace's SetUpFixture for every test beneath it, and
// SmokeRun's starts the whole app as a second process, signs into Steam again and briefly starts the bot - none of which a
// read-only contract check should pay for or risk.
namespace SkinAuto.Client.Smoke.Contracts;

[SetUpFixture]
public class ContractRun
{
    private static ContractHost? _host;

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        if (SmokeSettings.Backup() is { } backup && SmokeSettings.Passphrase() is { Length: > 0 } passphrase)
        {
            _host = await ContractHost.StartAsync(backup, passphrase);
        }
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    internal static ContractHost Ready()
    {
        if (_host is null)
        {
            Assert.Ignore($"No account: set {SmokeSettings.BackupPathVariable} and {SmokeSettings.PassphraseVariable}.");
        }

        return _host!;
    }
}