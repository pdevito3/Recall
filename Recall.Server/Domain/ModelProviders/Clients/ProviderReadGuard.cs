namespace Recall.Server.Domain.ModelProviders.Clients;

using System.Buffers;
using System.Text;

/// <summary>
/// The one place that reads the bytes of each provider, so an adapter and an SDK cannot go around a limit. A wait with no
/// byte ends at <see cref="ProviderLimits.Idle"/>, and an answer above its size ends when the size passes the limit. A byte that
/// is not UTF-8 in an answer with a 2xx status ends the read, because each reader of an answer turns it into U+FFFD, and the
/// person would read a changed word. An error stays readable, because its status decides and its words are optional.
/// </summary>
public sealed class ProviderReadGuard(ProviderLimits limits) : DelegatingHandler
{
    private const string StreamMediaType = "text/event-stream";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        wait.CancelAfter(limits.Idle);
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, wait.Token);
        }
        catch (OperationCanceledException) when (wait.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new ProviderSilentException();
        }

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        var isStream = mediaType == StreamMediaType;
        // The AWS event stream is binary: a frame holds its lengths and a CRC, so no byte is a line end and no rule of UTF-8 holds
        // across a frame. BedrockClient holds each frame to the limit of a line and reads its text as strict UTF-8.
        var isEventStream = mediaType == BedrockClient.EventStreamMediaType;
        var byteLimit = isStream || isEventStream ? limits.StreamBytes : limits.BodyBytes;
        var body = new GuardedStream(await response.Content.ReadAsStreamAsync(cancellationToken), limits.Idle, byteLimit, isStream ? limits.StreamLineBytes : long.MaxValue, response.IsSuccessStatusCode && !isEventStream);
        var guarded = new StreamContent(body);
        foreach (var header in response.Content.Headers)
            guarded.Headers.TryAddWithoutValidation(header.Key, header.Value);
        response.Content = guarded;
        return response;
    }

    private sealed class GuardedStream(Stream inner, TimeSpan idle, long byteLimit, long lineLimit, bool mustBeUtf8) : Stream
    {
        private readonly Decoder _strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetDecoder();
        private long _total;
        private long _line;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(idle);
            int read;
            try
            {
                read = await inner.ReadAsync(buffer, wait.Token);
            }
            catch (OperationCanceledException) when (wait.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new ProviderSilentException();
            }

            Count(buffer.Span[..read]);
            // A read of 0 bytes into a buffer of 0 bytes waits for data and is not the end of the body.
            if (mustBeUtf8 && (read > 0 || buffer.Length > 0))
                CheckUtf8(buffer.Span[..read]);
            return read;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count)
            => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        private void Count(ReadOnlySpan<byte> bytes)
        {
            _total += bytes.Length;
            var lastLineEnd = bytes.LastIndexOf((byte)'\n');
            _line = lastLineEnd >= 0 ? bytes.Length - lastLineEnd - 1 : _line + bytes.Length;
            if (_total > byteLimit || _line > lineLimit)
                throw new ProviderAnswerTooLargeException();
        }

        /// <summary>The decoder keeps a character that a read cut in two. At the end of the body, a cut character is a bad byte.</summary>
        private void CheckUtf8(ReadOnlySpan<byte> bytes)
        {
            var chars = ArrayPool<char>.Shared.Rent(bytes.Length + 4);
            try
            {
                _strict.GetChars(bytes, chars, flush: bytes.IsEmpty);
            }
            finally
            {
                ArrayPool<char>.Shared.Return(chars);
            }
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
