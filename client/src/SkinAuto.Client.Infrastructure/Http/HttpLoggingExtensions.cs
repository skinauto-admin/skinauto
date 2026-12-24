using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Http;

internal static class HttpLoggingExtensions
{
    // Category prefix matching: the bare handler name still controls every client, while one can be raised alone.
    public static IHttpClientBuilder AddHttpLogging(this IHttpClientBuilder builder) =>
        builder.AddHttpMessageHandler(sp => new LoggingHttpMessageHandler(
            sp.GetRequiredService<ILoggerFactory>().CreateLogger($"{typeof(LoggingHttpMessageHandler).FullName}.{builder.Name}")));
}