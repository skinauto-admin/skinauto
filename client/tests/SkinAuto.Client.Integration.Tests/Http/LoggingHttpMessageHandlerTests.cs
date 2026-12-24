using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SkinAuto.Client.Infrastructure.Http;
using System.Net;

namespace SkinAuto.Client.Integration.Tests.Http;

public class LoggingHttpMessageHandlerTests
{
    [Test]
    public void Redact_MasksSecretsButKeepsOtherParams()
    {
        var redacted = LoggingHttpMessageHandler.Redact(
            new Uri("https://market.csgo.com/api/v2/get-money?key=SUPERSECRET&currency=USD"));

        Assert.That(redacted, Does.Contain("key=***"));
        Assert.That(redacted, Does.Contain("currency=USD"));
        Assert.That(redacted, Does.Not.Contain("SUPERSECRET"));
    }

    [Test]
    public void Redact_WithoutQuery_ReturnsPath()
    {
        var redacted = LoggingHttpMessageHandler.Redact(new Uri("https://api.steampowered.com/x/y/v1/"));

        Assert.That(redacted, Is.EqualTo("https://api.steampowered.com/x/y/v1/"));
    }

    [Test]
    public void RedactBody_MasksSecretValuesButKeepsShape()
    {
        var redacted = LoggingHttpMessageHandler.RedactBody(
            "{\"access_token\":\"eyJabc\",\"shared_secret\":\"s3cr3t\",\"error\":\"bad\"}");

        Assert.That(redacted, Does.Not.Contain("eyJabc"));
        Assert.That(redacted, Does.Not.Contain("s3cr3t"));
        Assert.That(redacted, Does.Contain("\"access_token\":\"***\""));
        Assert.That(redacted, Does.Contain("\"shared_secret\":\"***\""));
        Assert.That(redacted, Does.Contain("\"error\":\"bad\""));
    }

    [Test]
    public void RedactBody_TruncatesOverLongBodies()
    {
        var redacted = LoggingHttpMessageHandler.RedactBody(new string('a', 5000));

        Assert.That(redacted, Has.Length.LessThan(5000));
        Assert.That(redacted, Does.EndWith("…"));
    }

    [Test]
    public async Task SendAsync_NonSuccess_ReturnsResponseWithBodyStillReadable()
    {
        var handler = new LoggingHttpMessageHandler(NullLogger<LoggingHttpMessageHandler>.Instance)
        {
            InnerHandler = new StubHandler(HttpStatusCode.BadRequest, "{\"error\":\"bad key\"}")
        };
        using var invoker = new HttpMessageInvoker(handler);

        var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://x/api?key=SECRET"), CancellationToken.None);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("{\"error\":\"bad key\"}"));
    }

    [Test]
    public async Task SendAsync_Success_PassesResponseThrough()
    {
        var handler = new LoggingHttpMessageHandler(NullLogger<LoggingHttpMessageHandler>.Instance)
        {
            InnerHandler = new StubHandler(HttpStatusCode.OK, "ok")
        };
        using var invoker = new HttpMessageInvoker(handler);

        var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://x/api"), CancellationToken.None);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public void SendAsync_WhenInnerThrows_Rethrows()
    {
        var handler = new LoggingHttpMessageHandler(NullLogger<LoggingHttpMessageHandler>.Instance)
        {
            InnerHandler = new ThrowingHandler()
        };
        using var invoker = new HttpMessageInvoker(handler);

        Assert.That(
            async () => await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://x/api"), CancellationToken.None),
            Throws.TypeOf<HttpRequestException>());
    }

    [Test]
    public async Task SendAsync_AtTrace_LogsBothBodiesAndLeavesTheResponseReadable()
    {
        var logger = new CapturingLogger(LogLevel.Trace);
        var handler = new LoggingHttpMessageHandler(logger) { InnerHandler = new StubHandler(HttpStatusCode.OK, "{\"ok\":true}") };
        using var invoker = new HttpMessageInvoker(handler);
        var request = new HttpRequestMessage(HttpMethod.Post, "https://x/api?key=SECRET")
        {
            Content = new StringContent("{\"q\":1}"),
        };

        var response = await invoker.SendAsync(request, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("{\"ok\":true}"));
            Assert.That(logger.Messages.Single(), Does.Contain("{\"q\":1}").And.Contain("{\"ok\":true}"));
            Assert.That(logger.Messages.Single(), Does.Contain("key=***"));
        }
    }

    [Test]
    public async Task SendAsync_AtDebug_LogsTheSummaryWithoutBodies()
    {
        var logger = new CapturingLogger(LogLevel.Debug);
        var handler = new LoggingHttpMessageHandler(logger) { InnerHandler = new StubHandler(HttpStatusCode.OK, "{\"ok\":true}") };
        using var invoker = new HttpMessageInvoker(handler);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://x/api"), CancellationToken.None);

        Assert.That(logger.Messages.Single(), Does.Not.Contain("{\"ok\":true}"));
    }

    // A chunked body has no Content-Length and used to be dropped from the log entirely, which hid the market's quote
    // payloads - the ones actually worth reading when a price decision looks wrong.
    [Test]
    public async Task SendAsync_StreamedResponse_IsLoggedAndStillReadable()
    {
        var logger = new CapturingLogger(LogLevel.Trace);
        var handler = new LoggingHttpMessageHandler(logger) { InnerHandler = new StubHandler(HttpStatusCode.OK, "streamed", declareLength: false) };
        using var invoker = new HttpMessageInvoker(handler);

        var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://x/catalog"), CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(logger.Messages.Single(), Does.Contain("streamed"));
            Assert.That(logger.Messages.Single(), Does.Contain("<none>"));
            Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("streamed"));
        }
    }

    // The splice is the load-bearing part: the log keeps a bounded prefix while the consumer must still receive every
    // byte. A body well past the peek window is the only case that exercises the seam between prefix and live stream.
    [Test]
    public async Task SendAsync_OversizedResponse_IsTruncatedInTheLogButDeliveredWhole()
    {
        var logger = new CapturingLogger(LogLevel.Trace);
        var handler = new LoggingHttpMessageHandler(logger) { InnerHandler = new StubHandler(HttpStatusCode.OK, new string('a', 70_000)) };
        using var invoker = new HttpMessageInvoker(handler);

        var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://x/big"), CancellationToken.None);
        var delivered = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(logger.Messages.Single(), Does.Contain("…"));
            Assert.That(logger.Messages.Single(), Has.Length.LessThan(10_000));
            Assert.That(delivered, Has.Length.EqualTo(70_000));
            Assert.That(delivered, Is.EqualTo(new string('a', 70_000)));
        }
    }

    // Streamed and oversized at once - the price catalog's shape, and the one the peek must not buffer whole.
    [Test]
    public async Task SendAsync_StreamedOversizedResponse_IsDeliveredWholeAcrossTheSplice()
    {
        var body = string.Concat(Enumerable.Range(0, 20_000).Select(i => (char)('a' + (i % 26))));
        var logger = new CapturingLogger(LogLevel.Trace);
        var handler = new LoggingHttpMessageHandler(logger) { InnerHandler = new StubHandler(HttpStatusCode.OK, body, declareLength: false) };
        using var invoker = new HttpMessageInvoker(handler);

        var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://x/catalog"), CancellationToken.None);

        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo(body));
    }

    [Test]
    public async Task SendAsync_EmptyResponseBody_IsReportedAsEmpty()
    {
        var logger = new CapturingLogger(LogLevel.Trace);
        var handler = new LoggingHttpMessageHandler(logger) { InnerHandler = new StubHandler(HttpStatusCode.OK, string.Empty) };
        using var invoker = new HttpMessageInvoker(handler);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://x/api"), CancellationToken.None);

        Assert.That(logger.Messages.Single(), Does.Contain("<empty>"));
    }

    private sealed class CapturingLogger(LogLevel enabled) : ILogger<LoggingHttpMessageHandler>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= enabled;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }

    private sealed class StubHandler(HttpStatusCode status, string body, bool declareLength = true) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new StringContent(body);
            if (!declareLength)
            {
                content.Headers.ContentLength = null;
            }

            return Task.FromResult(new HttpResponseMessage(status) { Content = content });
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("boom");
    }
}