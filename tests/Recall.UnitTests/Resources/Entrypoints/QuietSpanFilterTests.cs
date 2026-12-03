namespace Recall.UnitTests.Resources.Entrypoints;

using System.Diagnostics;
using Recall.Server.Resources.Entrypoints.Http;
using Shouldly;

public class QuietSpanFilterTests
{
    [Test]
    [Arguments(0, false)]
    [Arguments(1, false)]
    public void the_receive_span_of_a_poll_goes_to_no_exporter(int claimedCount, bool recorded)
    {
        // Arrange
        using var spans = new Spans("BackWave");
        var span = spans.Start(ActivityKind.Client, ("messaging.operation.name", "receive"), ("backwave.claimed_count", claimedCount));

        // Act
        Filter(span);

        // Assert
        span.Recorded.ShouldBe(recorded);
    }

    [Test]
    public void the_receive_span_of_a_poll_whose_claim_threw_goes_to_the_exporters()
    {
        // Arrange
        using var spans = new Spans("BackWave");
        var span = spans.Start(ActivityKind.Client, ("messaging.operation.name", "receive"));

        // Act
        Filter(span);

        // Assert
        span.Recorded.ShouldBeTrue();
    }

    [Test]
    public void the_process_span_of_a_job_goes_to_the_exporters()
    {
        // Arrange
        using var spans = new Spans("BackWave");
        var span = spans.Start(ActivityKind.Consumer, ("messaging.operation.name", "process"));

        // Act
        Filter(span);

        // Assert
        span.Recorded.ShouldBeTrue();
    }

    [Test]
    [Arguments("/", 200, false)]
    [Arguments("/assets/index-abc.js", 304, false)]
    [Arguments("/sessions/ses_01", 200, false)]
    [Arguments("/assets/missing.js", 404, true)]
    [Arguments("/", 500, true)]
    [Arguments("/api/v1/sessions", 200, true)]
    [Arguments("/auth/me", 200, true)]
    [Arguments("/mcp", 200, true)]
    [Arguments("/backwave", 200, true)]
    [Arguments("/backwave-mcp", 200, true)]
    public void the_request_span_of_a_file_of_the_spa_that_succeeded_goes_to_no_exporter(string path, int status, bool recorded)
    {
        // Arrange
        using var spans = new Spans("Microsoft.AspNetCore");
        var span = spans.Start(ActivityKind.Server, ("url.path", path), ("http.response.status_code", status));

        // Act
        Filter(span);

        // Assert
        span.Recorded.ShouldBe(recorded);
    }

    private static void Filter(Activity span)
    {
        using var filter = new QuietSpanFilter();
        filter.OnEnd(span);
    }

    private sealed class Spans : IDisposable
    {
        private readonly ActivitySource _source;
        private readonly ActivityListener _listener;
        private readonly List<Activity> _started = [];

        public Spans(string sourceName)
        {
            _source = new ActivitySource(sourceName);
            _listener = new ActivityListener
            {
                ShouldListenTo = candidate => candidate == _source,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            };
            ActivitySource.AddActivityListener(_listener);
        }

        public Activity Start(ActivityKind kind, params (string Key, object Value)[] tags)
        {
            var span = _source.StartActivity("span", kind).ShouldNotBeNull();
            foreach (var (key, value) in tags)
                span.SetTag(key, value);
            _started.Add(span);
            return span;
        }

        public void Dispose()
        {
            foreach (var span in _started)
                span.Dispose();
            _listener.Dispose();
            _source.Dispose();
        }
    }
}
