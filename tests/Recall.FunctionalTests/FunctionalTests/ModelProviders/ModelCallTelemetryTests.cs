namespace Recall.FunctionalTests.FunctionalTests.ModelProviders;

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Recall.FakeModelProvider;
using Recall.Server.Domain.ModelProviders;
using Recall.Server.Domain.ModelProviders.Clients;
using Recall.Server.Resources;
using Recall.Server.Resources.Jobs;
using Shouldly;

/// <summary>
/// Each call to a provider is one client span with the names of the OpenTelemetry gen_ai conventions, and two metrics. The
/// span ends after the stream, and it keeps the closed kind of a failure and no text of the provider.
/// </summary>
public sealed class ModelCallTelemetryTests : IDisposable
{
    private readonly ActivitySource _testSource = new("Recall.FunctionalTests.ModelCalls");
    private readonly ActivityListener _listener;
    private readonly MeterListener _meters = new();
    private readonly ConcurrentQueue<Activity> _spans = new();
    private readonly ConcurrentQueue<(string Name, double Value, ActivityTraceId? TraceId, Dictionary<string, object?> Tags)> _points = new();

    public ModelCallTelemetryTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is Telemetry.ServiceName or "Recall.FunctionalTests.ModelCalls" or "System.Net.Http",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _spans.Enqueue,
        };
        ActivitySource.AddActivityListener(_listener);

        _meters.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == Telemetry.ServiceName)
                listener.EnableMeasurementEvents(instrument);
        };
        _meters.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Point(instrument, value, tags));
        _meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Point(instrument, value, tags));
        _meters.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _meters.Dispose();
        _testSource.Dispose();
    }

    private void Point<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        where T : struct
        => _points.Enqueue((instrument.Name, Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture), Activity.Current?.TraceId, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)));

    private static (ServiceProvider Services, IModelProviderClient Client) Client()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddModelProviders();
        var provider = services.BuildServiceProvider();
        return (provider, provider.GetRequiredService<IModelProviderClient>());
    }

    private Activity ModelSpanOf(ActivityTraceId traceId) => _spans.Single(span => span.TraceId == traceId && span.GetTagItem("gen_ai.operation.name") is not null);

    [Test]
    [Arguments(ModelProviderKind.Anthropic, "anthropic", 1L, 5L)]
    [Arguments(ModelProviderKind.OpenAiCompatible, "openai", 1L, 1L)]
    [Arguments(ModelProviderKind.Bedrock, "aws.bedrock", 7L, 5L)]
    public async Task an_answer_gives_one_client_span_with_the_model_and_the_tokens_and_both_metrics(ModelProviderKind kind, string providerName, long inputTokens, long outputTokens)
    {
        // Arrange
        var key = CleanupScenario.NewKey();
        await using var fake = await FakeModelProvider.StartAsync(key);
        var (services, client) = Client();
        await using var _ = services;
        var endpoint = new ModelEndpoint(kind, CleanupScenario.BaseUrlOf(fake, kind), key);

        // Act
        ProviderReply<string> reply;
        ActivityTraceId traceId;
        using (var test = _testSource.StartActivity("test").ShouldNotBeNull())
        {
            traceId = test.TraceId;
            reply = await client.CompleteAsync(endpoint, FakeModelProvider.ModelId, "Clean this up.", "some words", CancellationToken.None);
        }

        // Assert
        reply.ShouldBeOfType<ProviderReply<string>.Answered>();
        var span = ModelSpanOf(traceId);
        span.DisplayName.ShouldBe($"chat {FakeModelProvider.ModelId}");
        span.Kind.ShouldBe(ActivityKind.Client);
        span.Status.ShouldBe(ActivityStatusCode.Unset);
        span.GetTagItem("gen_ai.operation.name").ShouldBe("chat");
        span.GetTagItem("gen_ai.provider.name").ShouldBe(providerName);
        span.GetTagItem("gen_ai.request.model").ShouldBe(FakeModelProvider.ModelId);
        span.GetTagItem("server.address").ShouldBe(new Uri(endpoint.BaseUrl!).Host);
        span.GetTagItem("gen_ai.usage.input_tokens").ShouldBe(inputTokens);
        span.GetTagItem("gen_ai.usage.output_tokens").ShouldBe(outputTokens);
        span.GetTagItem("error.type").ShouldBeNull();
        _spans.ShouldContain(child => child.ParentSpanId == span.SpanId && child.Source.Name == "System.Net.Http", "The HTTP call is a child, so the span holds the whole stream.");

        var points = _points.Where(point => point.TraceId == traceId).ToList();
        var duration = points.Where(point => point.Name == "gen_ai.client.operation.duration").ShouldHaveSingleItem();
        duration.Tags["gen_ai.operation.name"].ShouldBe("chat");
        duration.Tags["gen_ai.provider.name"].ShouldBe(providerName);
        duration.Tags["gen_ai.request.model"].ShouldBe(FakeModelProvider.ModelId);
        duration.Tags.ShouldNotContainKey("error.type");
        duration.Value.ShouldBeGreaterThanOrEqualTo(span.Duration.TotalSeconds * 0.5);
        var tokens = points.Where(point => point.Name == "gen_ai.client.token.usage").ToDictionary(point => (string)point.Tags["gen_ai.token.type"]!, point => point.Value);
        tokens.ShouldBe(new Dictionary<string, double> { ["input"] = inputTokens, ["output"] = outputTokens });
    }

    [Test]
    public async Task an_anthropic_answer_with_no_usage_is_an_answer_with_no_tokens()
    {
        // Arrange
        var key = CleanupScenario.NewKey();
        await using var fake = await FakeModelProvider.StartAsync(key);
        fake.Behavior.NoUsage = true;
        var (services, client) = Client();
        await using var _ = services;
        var endpoint = new ModelEndpoint(ModelProviderKind.Anthropic, CleanupScenario.BaseUrlOf(fake, ModelProviderKind.Anthropic), key);

        // Act
        ProviderReply<string> reply;
        ActivityTraceId traceId;
        using (var test = _testSource.StartActivity("test").ShouldNotBeNull())
        {
            traceId = test.TraceId;
            reply = await client.CompleteAsync(endpoint, FakeModelProvider.ModelId, "Clean this up.", "some words", CancellationToken.None);
        }

        // Assert
        reply.ShouldBeOfType<ProviderReply<string>.Answered>();
        var span = ModelSpanOf(traceId);
        span.GetTagItem("error.type").ShouldBeNull();
        span.GetTagItem("gen_ai.usage.input_tokens").ShouldBeNull();
        span.GetTagItem("gen_ai.usage.output_tokens").ShouldBeNull();
        _points.Where(point => point.TraceId == traceId).Where(point => point.Name == "gen_ai.client.token.usage").ShouldBeEmpty();
    }

    [Test]
    [Arguments(ModelProviderKind.Anthropic)]
    [Arguments(ModelProviderKind.OpenAiCompatible)]
    [Arguments(ModelProviderKind.Bedrock)]
    public async Task a_failure_gives_its_closed_kind_and_status_and_no_words_of_the_provider(ModelProviderKind kind)
    {
        // Arrange
        var key = CleanupScenario.NewKey();
        await using var fake = await FakeModelProvider.StartAsync(key);
        fake.Behavior.Mode = FakeMode.EchoError;
        var (services, client) = Client();
        await using var _ = services;
        var endpoint = new ModelEndpoint(kind, CleanupScenario.BaseUrlOf(fake, kind), key);
        const string words = "the words of a person";

        // Act
        ProviderReply<string> reply;
        ActivityTraceId traceId;
        using (var test = _testSource.StartActivity("test").ShouldNotBeNull())
        {
            traceId = test.TraceId;
            reply = await client.CompleteAsync(endpoint, FakeModelProvider.ModelId, "Clean this up.", words, CancellationToken.None);
        }

        // Assert
        var failure = reply.ShouldBeOfType<ProviderReply<string>.Failed>().Failure;
        var span = ModelSpanOf(traceId);
        span.Status.ShouldBe(ActivityStatusCode.Error);
        span.StatusDescription.ShouldBe(failure.Kind.ToString());
        span.GetTagItem("error.type").ShouldBe(failure.Kind.ToString());
        span.GetTagItem("http.response.status_code").ShouldBe(failure.StatusCode);
        failure.StatusCode.ShouldNotBeNull();
        var text = $"{span.DisplayName} {span.StatusDescription} {string.Join(' ', span.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"))} {string.Join(' ', span.Events.Select(item => item.Name))}";
        text.ShouldNotContain(words);
        text.ShouldNotContain(key);
        _points.Where(point => point.TraceId == traceId).Where(point => point.Name == "gen_ai.client.operation.duration").ShouldHaveSingleItem()
            .Tags["error.type"].ShouldBe(failure.Kind.ToString());
    }

    [Test]
    public async Task a_fault_that_no_rule_knows_fails_the_span_and_counts_as_an_error_with_its_type_and_no_message()
    {
        // Arrange
        const string words = "the words that a provider echoed";
        var call = new ModelCall(ModelCall.Chat, ModelProviderKind.Anthropic, "some-model", "example.com", 443);

        // Act
        ProviderReply<string> reply;
        ActivityTraceId traceId;
        using (var test = _testSource.StartActivity("test").ShouldNotBeNull())
        {
            traceId = test.TraceId;
            reply = await ProviderCall.RunAsync<string>(call, TimeSpan.FromMinutes(1), _ => throw new InvalidOperationException(words), CancellationToken.None);
        }

        // Assert
        reply.ShouldBeOfType<ProviderReply<string>.Failed>().Failure.Kind.ShouldBe(ProviderFailureKind.BadOutput);
        var span = ModelSpanOf(traceId);
        span.Status.ShouldBe(ActivityStatusCode.Error);
        span.GetTagItem("error.type").ShouldBe(nameof(ProviderFailureKind.BadOutput));
        var exception = span.Events.Where(item => item.Name == "exception").ShouldHaveSingleItem();
        var recorded = exception.Tags.ToDictionary(tag => tag.Key, tag => tag.Value);
        recorded["exception.type"].ShouldBe(typeof(JobFailureException).FullName);
        recorded["exception.message"].ShouldBe(typeof(InvalidOperationException).FullName);
        string.Join(' ', recorded.Values).ShouldNotContain(words);
        _points.Where(point => point.TraceId == traceId).Where(point => point.Name == "app.errors").ShouldHaveSingleItem()
            .Tags["exception.type"].ShouldBe(nameof(InvalidOperationException));
    }
}
