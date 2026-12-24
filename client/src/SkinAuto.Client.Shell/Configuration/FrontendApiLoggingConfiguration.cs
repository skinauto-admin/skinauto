using SkinAuto.Client.Infrastructure.Http;
using System.Diagnostics;
using System.Text;

namespace SkinAuto.Client.Shell.Configuration;

internal static class FrontendApiLoggingConfiguration
{
    internal const string Category = "SkinAuto.Client.Frontend.Api";
    private const long MaxBytes = 64 * 1024;

    public static WebApplication UseFrontendApiLogging(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(Category);

        app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/api") || !logger.IsEnabled(LogLevel.Information))
            {
                await next();
                return;
            }

            context.Request.EnableBuffering();
            var requestBody = await ReadRequestAsync(context.Request);

            var originalBody = context.Response.Body;
            using var capture = new MemoryStream();
            context.Response.Body = capture;

            var start = Stopwatch.GetTimestamp();
            try
            {
                await next();
            }
            finally
            {
                var elapsed = (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var responseBody = ReadCapture(capture);
                capture.Position = 0;
                await capture.CopyToAsync(originalBody);
                context.Response.Body = originalBody;

                logger.FrontendExchange(
                    context.Request.Method,
                    context.Request.Path + context.Request.QueryString,
                    context.Response.StatusCode,
                    elapsed,
                    requestBody,
                    responseBody);
            }
        });

        return app;
    }

    private static async Task<string> ReadRequestAsync(HttpRequest request)
    {
        if (request.ContentLength is null or 0)
        {
            return "<none>";
        }

        if (request.ContentLength > MaxBytes)
        {
            return "<body omitted (large)>";
        }

        request.Body.Position = 0;
        using var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        request.Body.Position = 0;
        return Format(body);
    }

    private static string ReadCapture(MemoryStream capture) =>
        capture.Length > MaxBytes
            ? "<body omitted (large)>"
            : Format(Encoding.UTF8.GetString(capture.GetBuffer(), 0, (int)capture.Length));

    private static string Format(string body) =>
        string.IsNullOrEmpty(body) ? "<empty>" : LoggingHttpMessageHandler.RedactBody(body);
}