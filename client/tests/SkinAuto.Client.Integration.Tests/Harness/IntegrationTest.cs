namespace SkinAuto.Client.Integration.Tests.Harness;

public abstract class IntegrationTest
{
    protected ClientAppHost Host { get; private set; } = null!;

    protected HttpClient Client => Host.Client;

    [OneTimeSetUp]
    public async Task StartHost() => Host = await ClientAppHost.StartAsync();

    [OneTimeTearDown]
    public async Task StopHost() => await Host.DisposeAsync();

    [SetUp]
    public async Task ResetBetweenTests()
    {
        Host.ResetStubs();
        await Host.ResetStateAsync();
    }
}