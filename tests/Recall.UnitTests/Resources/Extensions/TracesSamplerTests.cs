namespace Recall.UnitTests.Resources.Extensions;

using System.Diagnostics;
using Recall.Server.Resources.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Trace;
using Shouldly;

[NotInParallel(TestConstraints.StaticLogger)]
public class TracesSamplerTests
{
    [Test]
    public void a_span_whose_caller_did_not_sample_its_trace_is_recorded_by_default()
    {
        // Arrange
        using var host = new TracingHost(sampler: null);

        // Act
        using var span = host.StartChildOfUnsampledParent();

        // Assert
        span.ShouldNotBeNull().Recorded.ShouldBeTrue();
    }

    [Test]
    public void the_sampler_in_OTEL_TRACES_SAMPLER_wins_over_the_default()
    {
        // Arrange
        using var host = new TracingHost(sampler: "parentbased_always_on");

        // Act
        using var span = host.StartChildOfUnsampledParent();

        // Assert
        (span?.Recorded ?? false).ShouldBeFalse();
    }

    /// <summary>A host with the tracing of the server, whose spans come from a source that only this host listens to.</summary>
    private sealed class TracingHost : IDisposable
    {
        private readonly string _sourceName = $"sampler-test-{Guid.NewGuid():N}";
        private readonly IHost _host;
        private readonly ActivitySource _source;

        public TracingHost(string? sampler)
        {
            var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { ApplicationName = _sourceName });
            if (sampler is not null)
                builder.Configuration.AddInMemoryCollection([new("OTEL_TRACES_SAMPLER", sampler)]);
            builder.AddServiceDefaults();
            _host = builder.Build();
            _host.Services.GetRequiredService<TracerProvider>();
            _source = new ActivitySource(_sourceName);
        }

        public Activity? StartChildOfUnsampledParent()
        {
            var parent = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.None, isRemote: true);
            return _source.StartActivity("span", ActivityKind.Server, parent);
        }

        public void Dispose()
        {
            _source.Dispose();
            _host.Dispose();
        }
    }
}
