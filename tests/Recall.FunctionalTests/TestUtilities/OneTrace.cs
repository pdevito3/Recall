namespace Recall.FunctionalTests.TestUtilities;

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using Recall.Server.Resources;
using Serilog.Events;

/// <summary>
/// Runs work in a trace of its own, so a test reads the logs and the metric points of that work only, and not the ones of
/// the tests that run at the same time. A measurement runs on the thread of the work, inside its span, so its trace tells it apart.
/// </summary>
public sealed class OneTrace : IDisposable
{
    private readonly Activity _root = new Activity("test").SetIdFormat(ActivityIdFormat.W3C).Start();
    private readonly MeterListener _meters = new();
    private readonly ConcurrentQueue<Point> _points = new();

    public OneTrace()
    {
        _meters.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == Telemetry.ServiceName)
                listener.EnableMeasurementEvents(instrument);
        };
        _meters.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, value, tags));
        _meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument, value, tags));
        _meters.Start();
    }

    public sealed record Point(string Name, double Value, IReadOnlyDictionary<string, object?> Tags);

    public ActivityTraceId TraceId => _root.TraceId;

    /// <summary>The span that the work runs in, as the span of a job is for the code of the job.</summary>
    public Activity Root => _root;

    /// <summary>The points of one metric in this trace.</summary>
    public IReadOnlyList<Point> PointsOf(string metric) => _points.Where(point => point.Name == metric).ToList();

    /// <summary>The log lines of this trace, at one level.</summary>
    public IReadOnlyList<LogEvent> LogsAt(LogEventLevel level) => TestingWebApplicationFactory.Instance.CapturedLogs.InTrace(TraceId).Where(e => e.Level == level).ToList();

    private void Record<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        where T : struct
    {
        if (Activity.Current?.TraceId == _root.TraceId)
            _points.Enqueue(new Point(instrument.Name, Convert.ToDouble(value, CultureInfo.InvariantCulture), tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)));
    }

    public void Dispose()
    {
        _meters.Dispose();
        _root.Stop();
        Activity.Current = null;
    }
}
