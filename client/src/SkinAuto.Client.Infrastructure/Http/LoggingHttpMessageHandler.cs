using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace SkinAuto.Client.Infrastructure.Http;

public sealed partial class LoggingHttpMessageHandler(ILogger logger) : DelegatingHandler
{
    private const int MaxBodyChars = 2000;
    private const long MaxBodyBytes = 64 * 1024;
    private const int PeekBytes = 16 * 1024;
    private static readonly string[] SensitiveParams = ["key", "access_token", "s", "password"];

    // Masks the value of any secret-bearing JSON key so Steam/market error bodies can't leak tokens/secrets into logs.
    [GeneratedRegex("\"(access_token|refresh_token|token|shared_secret|identity_secret|revocation_code|password|api_?key|steamid)\"\\s*:\\s*\"[^\"]*\"", RegexOptions.IgnoreCase)]
    private static partial Regex SensitiveBody();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var target = $"{request.Method.Method} {Redact(request.RequestUri)}";
        var wholeExchange = logger.IsEnabled(LogLevel.Trace);

        // Read before sending: the request content is consumed by the send.
        var requestBody = wholeExchange ? await ReadBodyAsync(request.Content, cancellationToken) : string.Empty;
        var start = Stopwatch.GetTimestamp();

        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
        }
        catch (Exception e)
        {
            logger.Failed(target, Elapsed(start), e);
            throw;
        }

        var elapsed = Elapsed(start);
        if (wholeExchange)
        {
            logger.Exchange(target, (int)response.StatusCode, elapsed, requestBody, await ReadResponseBodyAsync(response, cancellationToken));
        }
        else if (response.IsSuccessStatusCode)
        {
            logger.Ok(target, (int)response.StatusCode, elapsed);
        }
        else
        {
            logger.Failure(target, (int)response.StatusCode, elapsed, await ReadResponseBodyAsync(response, cancellationToken));
        }

        return response;
    }

    private static long Elapsed(long start) => (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;

    // Responses are peeked, never swallowed. A chunked body has no Content-Length, and the old rule dropped those from
    // the log outright - which hid exactly the payloads worth reading, because the market sends its quotes chunked.
    // Reading a bounded prefix and splicing it back in front of the untouched remainder gives the log a truncated body
    // while the consumer still receives every byte. Memory stays flat at PeekBytes, which is load-bearing rather than
    // tidy: the price catalog is parsed as a stream because buffering one whole cost 1.2GB on the large-object heap.
    private static async Task<string> ReadResponseBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var content = response.Content;
        if (content is null)
        {
            return "<none>";
        }

        if (content.Headers.ContentLength == 0)
        {
            return "<empty>";
        }

        try
        {
            var stream = await content.ReadAsStreamAsync(cancellationToken);
            var prefix = new byte[PeekBytes];
            var read = await stream.ReadAtLeastAsync(prefix, PeekBytes, throwOnEndOfStream: false, cancellationToken);
            var whole = read < PeekBytes;

            HttpContent spliced = whole
                ? new ByteArrayContent(prefix, 0, read)
                : new StreamContent(new PrefixedStream(prefix, read, stream));
            foreach (var header in content.Headers)
            {
                spliced.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            response.Content = spliced;
            if (read == 0)
            {
                return "<empty>";
            }

            var suffix = whole ? string.Empty : "…<truncated>";
            return RedactBody(Encoding.UTF8.GetString(prefix, 0, read) + suffix);
        }
        catch
        {
            return "<unreadable body>";
        }
    }

    // Kept for request bodies, which are already buffered by the time they are sent.
    private static async Task<string> ReadBodyAsync(
        HttpContent? content, CancellationToken cancellationToken, bool bufferUnknownLength = false)
    {
        if (content is null)
        {
            return "<none>";
        }

        var length = content.Headers.ContentLength;
        if (length > MaxBodyBytes || (length is null && !bufferUnknownLength))
        {
            return "<body omitted (streamed or large)>";
        }

        try
        {
            await content.LoadIntoBufferAsync(MaxBodyBytes, cancellationToken);
            var body = await content.ReadAsStringAsync(cancellationToken);
            return string.IsNullOrEmpty(body) ? "<empty>" : RedactBody(body);
        }
        catch
        {
            return "<unreadable body>";
        }
    }

    public static string RedactBody(string body)
    {
        var trimmed = body.Length > MaxBodyChars ? string.Concat(body.AsSpan(0, MaxBodyChars), "…") : body;
        return SensitiveBody().Replace(trimmed, "\"$1\":\"***\"");
    }

    internal static string Redact(Uri? uri)
    {
        if (uri is null)
        {
            return "<null>";
        }

        var path = uri.GetLeftPart(UriPartial.Path);
        if (string.IsNullOrEmpty(uri.Query))
        {
            return path;
        }

        var pairs = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair =>
        {
            var eq = pair.IndexOf('=');
            if (eq < 0)
            {
                return pair;
            }

            var name = pair[..eq];
            return SensitiveParams.Contains(name, StringComparer.OrdinalIgnoreCase) ? $"{name}=***" : pair;
        });

        return $"{path}?{string.Join('&', pairs)}";
    }

    // Replays the bytes already taken for the log, then hands the caller straight back to the live stream. Forward-only
    // by design: the consumer gets one pass over the full body, exactly as it would have without the peek.
    private sealed class PrefixedStream(byte[] prefix, int prefixLength, Stream rest) : Stream
    {
        private int _replayed;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_replayed >= prefixLength)
            {
                return rest.Read(buffer);
            }

            var take = Math.Min(buffer.Length, prefixLength - _replayed);
            prefix.AsSpan(_replayed, take).CopyTo(buffer);
            _replayed += take;
            return take;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_replayed >= prefixLength)
            {
                return await rest.ReadAsync(buffer, cancellationToken);
            }

            var take = Math.Min(buffer.Length, prefixLength - _replayed);
            prefix.AsMemory(_replayed, take).CopyTo(buffer);
            _replayed += take;
            return take;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                rest.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}