namespace Recall.FunctionalTests.FunctionalTests.Telemetry;

using Recall.Server.Domain.Tenants.Features;
using Recall.SharedTestHelpers.EntityGraphs;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using Shouldly;
using Telemetry = Recall.Server.Resources.Telemetry;

public class MetricsTests : TestBase
{
    [Test]
    public async Task feature_slice_duration_and_framework_meters_are_exported()
    {
        // Arrange
        TestGraph.Start(out _).AddTenant(out var tenant);
        await AddAsync(tenant);
        await SendAsync(new GetTenant.Query(tenant.Id));

        // Act
        var factory = TestingWebApplicationFactory.Instance;
        factory.Services.GetRequiredService<MeterProvider>().ForceFlush().ShouldBeTrue();

        // Assert
        var exported = factory.ExportedMetrics.Snapshot();

        exported.ShouldContain(m => m.Name == "app.request.duration" && m.MeterName == "Recall.Server");
        exported.ShouldContain(m => m.MeterName == "Microsoft.EntityFrameworkCore");
    }

    [Test]
    public async Task the_feature_slice_duration_has_buckets_in_seconds()
    {
        // Arrange
        TestGraph.Start(out _).AddTenant(out var tenant);
        await AddAsync(tenant);
        await SendAsync(new GetTenant.Query(tenant.Id));

        // Act
        var factory = TestingWebApplicationFactory.Instance;
        factory.Services.GetRequiredService<MeterProvider>().ForceFlush().ShouldBeTrue();

        // Assert
        var duration = factory.ExportedMetrics.Snapshot().Last(m => m.Name == "app.request.duration");
        var bounds = new List<double>();
        foreach (var bucket in duration.MetricPoints[0].GetHistogramBuckets())
            bounds.Add(bucket.ExplicitBound);
        bounds.ShouldBe([.. Telemetry.RequestDurationBuckets, double.PositiveInfinity]);
        bounds[0].ShouldBeLessThan(0.01, "a fast request in seconds needs a bucket under 10 ms");
    }
}
