using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SkinAuto.Client.Application;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure;

namespace SkinAuto.Client.Integration.Tests.Platform;

public class DiValidationTests
{
    [Test]
    public void ApplicationAndInfrastructure_ContainerValidatesOnBuild()
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-di-{Guid.NewGuid():N}");
        try
        {
            var services = new ServiceCollection();
            services.AddClientApplication();
            services.AddClientInfrastructure(new ConfigurationBuilder().Build(), dataDirectory);

            using var provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true,
            });

            Assert.That(provider, Is.Not.Null);
        }
        finally
        {
            if (Directory.Exists(dataDirectory))
            {
                Directory.Delete(dataDirectory, recursive: true);
            }
        }
    }
}