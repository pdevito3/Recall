namespace Recall.Server.Domain.ModelProviders;

using System.Diagnostics.Metrics;
using Resources;

/// <summary>The two client metrics of the OpenTelemetry gen_ai conventions, with the bucket bounds that the conventions advise.</summary>
public static class ModelProviderMetrics
{
    public static readonly Histogram<double> OperationDuration = Telemetry.Meter.CreateHistogram(
        "gen_ai.client.operation.duration",
        unit: "s",
        description: "Duration of a call to a model provider, to the end of its stream",
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.01, 0.02, 0.04, 0.08, 0.16, 0.32, 0.64, 1.28, 2.56, 5.12, 10.24, 20.48, 40.96, 81.92] });

    public static readonly Histogram<long> TokenUsage = Telemetry.Meter.CreateHistogram(
        "gen_ai.client.token.usage",
        unit: "{token}",
        description: "Tokens that a model provider counted in one call, tagged with gen_ai.token.type",
        advice: new InstrumentAdvice<long> { HistogramBucketBoundaries = [1, 4, 16, 64, 256, 1024, 4096, 16384, 65536, 262144, 1048576, 4194304, 16777216, 67108864] });
}
