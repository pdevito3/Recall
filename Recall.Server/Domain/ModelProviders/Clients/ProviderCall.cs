namespace Recall.Server.Domain.ModelProviders.Clients;

using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Anthropic.Exceptions;
using Resources;
using Resources.Jobs;
using Serilog;

/// <summary>The provider sent no byte in the idle limit, or its stream ended before its end.</summary>
public sealed class ProviderSilentException : Exception;

/// <summary>The answer is above a limit of <see cref="ProviderLimits"/>. The same request gets the same answer.</summary>
public sealed class ProviderAnswerTooLargeException : Exception;

/// <summary>The address of the provider is one that <see cref="ProviderAddressRule"/> refuses.</summary>
public sealed class ProviderAddressRefusedException : Exception;

/// <summary>The time of <see cref="ProviderLimits.NoWords"/> ended with no word and no thought of the model.</summary>
public sealed class ProviderNoWordsException : Exception;

/// <summary>Counts the words and thoughts of a model as its progress, so bytes with no words end at a limit that is far under the limit of the call.</summary>
public sealed class WordWatch : IDisposable
{
    private readonly CancellationTokenSource _noWords;
    private readonly CancellationTokenSource _wait;
    private readonly TimeSpan _limit;

    private WordWatch(TimeSpan limit, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        _limit = limit;
        _noWords = new CancellationTokenSource(limit, timeProvider);
        _wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _noWords.Token);
    }

    public CancellationToken Token => _wait.Token;

    public void Saw(string? words)
    {
        if (!string.IsNullOrWhiteSpace(words))
            _noWords.CancelAfter(_limit);
    }

    public static async Task<T> RunAsync<T>(TimeSpan limit, TimeProvider timeProvider, Func<WordWatch, Task<T>> read, CancellationToken cancellationToken)
    {
        using var watch = new WordWatch(limit, timeProvider, cancellationToken);
        try
        {
            return await read(watch);
        }
        catch (Exception) when (watch.Token.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new ProviderNoWordsException();
        }
    }

    public void Dispose()
    {
        _wait.Dispose();
        _noWords.Dispose();
    }
}

/// <summary>The one way that an adapter runs a call: each fault of the provider becomes a failure, and no exception leaves.</summary>
public static class ProviderCall
{
    /// <summary>
    /// Runs the call in its own client span, which ends after the last byte of a stream. A provider can repeat the words of a
    /// request in any text, so the span keeps the closed kind of a failure, its status code, and the token counts, and no text.
    /// </summary>
    public static async Task<ProviderReply<T>> RunAsync<T>(ModelCall call, TimeSpan limit, Func<CancellationToken, Task<ProviderReply<T>>> work, CancellationToken cancellationToken)
    {
        using var span = Telemetry.Trace([("gen_ai.operation.name", call.Operation), ("gen_ai.provider.name", call.ProviderName)], call.SpanName, ActivityKind.Client);
        span?.SetTag("gen_ai.request.model", call.Model);
        span?.SetTag("server.address", call.ServerAddress);
        span?.SetTag("server.port", call.ServerPort);
        var started = Stopwatch.GetTimestamp();
        string? errorType = null;
        try
        {
            var reply = await GuardedAsync(span, limit, work, cancellationToken);
            errorType = (reply as ProviderReply<T>.Failed)?.Failure.Kind.ToString();
            Record(span, call, reply);
            return reply;
        }
        catch (OperationCanceledException)
        {
            // A stop of the run or of the host is no outcome of the provider, so the span keeps no error status.
            errorType = typeof(OperationCanceledException).FullName;
            span?.SetTag("error.type", errorType);
            throw;
        }
        finally
        {
            ModelProviderMetrics.OperationDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, MetricTags(call, errorType));
        }
    }

    private static async Task<ProviderReply<T>> GuardedAsync<T>(Activity? span, TimeSpan limit, Func<CancellationToken, Task<ProviderReply<T>>> call, CancellationToken cancellationToken)
    {
        using var whole = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        whole.CancelAfter(limit);
        try
        {
            return await call(whole.Token);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // A stop of the host returns the lease, so this is no failure of the provider, and an SDK can wrap it.
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception fault)
        {
            if (whole.IsCancellationRequested)
                return new ProviderReply<T>.Failed(ProviderFailureText.NoAnswer());

            var (failure, known) = Classify(fault);
            if (!known)
                RecordUnknown(span, fault);
            return new ProviderReply<T>.Failed(failure);
        }
    }

    private static void Record<T>(Activity? span, ModelCall call, ProviderReply<T> reply)
    {
        switch (reply)
        {
            case ProviderReply<T>.Answered { Usage: { } usage }:
                span?.SetTag("gen_ai.usage.input_tokens", usage.InputTokens);
                span?.SetTag("gen_ai.usage.output_tokens", usage.OutputTokens);
                if (usage.InputTokens is { } input)
                    ModelProviderMetrics.TokenUsage.Record(input, [.. MetricTags(call, errorType: null), new("gen_ai.token.type", "input")]);
                if (usage.OutputTokens is { } output)
                    ModelProviderMetrics.TokenUsage.Record(output, [.. MetricTags(call, errorType: null), new("gen_ai.token.type", "output")]);
                break;
            case ProviderReply<T>.Failed { Failure: var failure }:
                span?.SetTag("error.type", failure.Kind.ToString());
                span?.SetTag("http.response.status_code", failure.StatusCode);
                span?.SetStatus(ActivityStatusCode.Error, failure.Kind.ToString());
                break;
        }
    }

    private static KeyValuePair<string, object?>[] MetricTags(ModelCall call, string? errorType)
    {
        List<KeyValuePair<string, object?>> tags = [new("gen_ai.operation.name", call.Operation), new("gen_ai.provider.name", call.ProviderName)];
        if (call.Model is not null)
            tags.Add(new("gen_ai.request.model", call.Model));
        if (errorType is not null)
            tags.Add(new("error.type", errorType));
        return [.. tags];
    }

    /// <summary>
    /// A fault that no rule of <see cref="FailureFor"/> knows is a fault of the adapter, not of the provider. It still ends as a
    /// failure, and it counts as a server error. The span and the log keep its type and its frames: its message can hold the
    /// words of the provider.
    /// </summary>
    private static void RecordUnknown(Activity? span, Exception fault)
    {
        var recorded = new JobFailureException(fault);
        span?.AddException(recorded);
        Telemetry.Errors.Add(1, new KeyValuePair<string, object?>("exception.type", fault.GetType().Name));
        Log.ForContext(typeof(ProviderCall)).Here().Error(recorded, "A call to a model provider failed with {ExceptionType}, which no rule of the failures knows", fault.GetType().FullName);
    }

    /// <summary>
    /// A later try can help only when the network or the provider is at fault. Any other fault means that the bytes of the
    /// answer are not ones that the app can read, and the same bytes come again. The first known type in the chain decides,
    /// because the HTTP stack and an SDK wrap what they catch.
    /// </summary>
    public static ProviderFailure FailureFor(Exception fault) => Classify(fault).Failure;

    private static (ProviderFailure Failure, bool Known) Classify(Exception fault)
    {
        var chain = ChainOf(fault).ToList();
        if (chain.Any(link => link is ProviderAddressRefusedException))
            return (ProviderFailureText.AddressRefused(), true);
        if (chain.Any(link => link is ProviderNoWordsException))
            return (ProviderFailureText.NoWords(), true);
        if (chain.Any(link => link is ProviderAnswerTooLargeException or JsonException or AnthropicInvalidDataException or DecoderFallbackException))
            return (ProviderFailureText.Unusable(), true);
        if (chain.Any(link => link is HttpRequestException { HttpRequestError: HttpRequestError.InvalidResponse }))
            return (ProviderFailureText.Unusable(), true);
        return chain.Any(IsTransport) ? (ProviderFailureText.NoAnswer(), true) : (ProviderFailureText.Unusable(), false);
    }

    private static bool IsTransport(Exception link)
        => link is ProviderSilentException or HttpRequestException or IOException or SocketException or TimeoutException or OperationCanceledException or AnthropicException;

    private static IEnumerable<Exception> ChainOf(Exception fault)
    {
        for (var link = fault; link is not null; link = link.InnerException)
            yield return link;
    }
}
