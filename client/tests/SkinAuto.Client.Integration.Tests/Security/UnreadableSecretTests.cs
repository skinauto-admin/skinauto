using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Security;

public sealed class UnreadableSecretTests : IntegrationTest
{
    [Test]
    public async Task ASecretThisMachineCannotDecrypt_ReadsAsMissing()
    {
        await Host.SetMarketKeyAsync("key-from-another-machine");
        await CorruptAsync();

        using var scope = Host.CreateScope();
        var key = await scope.ServiceProvider.GetRequiredService<ISecretStore>()
            .GetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot));

        Assert.That(key, Is.Null);
    }

    [Test]
    public async Task ASecretThisMachineCannotDecrypt_CanBeEnteredAgain()
    {
        await Host.SetMarketKeyAsync("key-from-another-machine");
        await CorruptAsync();

        await Host.SetMarketKeyAsync("key-entered-again");

        using var scope = Host.CreateScope();
        Assert.That(
            await scope.ServiceProvider.GetRequiredService<ISecretStore>().GetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot)),
            Is.EqualTo("key-entered-again"));
    }

    [Test]
    public async Task TheOperatorsScreen_StillLoads_WhenAMarketKeyCannotBeDecrypted()
    {
        await Host.SetMarketKeyAsync("key-from-another-machine");
        await CorruptAsync();

        var response = await Client.GetAsync("/api/operators");

        Assert.That(response.IsSuccessStatusCode, Is.True);
    }

    private async Task CorruptAsync()
    {
        using var scope = Host.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ClientDbContext>().Database
            .ExecuteSqlRawAsync("UPDATE \"protected_secrets\" SET \"Ciphertext\" = 'CfDJ8-from-another-machine'");
    }
}