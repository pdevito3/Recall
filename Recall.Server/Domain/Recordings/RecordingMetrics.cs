namespace Recall.Server.Domain.Recordings;

using System.Diagnostics.Metrics;
using Resources;

public static class RecordingMetrics
{
    public const string Completed = "Completed";

    public static readonly Counter<long> TranscriptionsEnded = Telemetry.Meter.CreateCounter<long>(
        "app.transcriptions.ended",
        unit: "{recording}",
        description: "Number of transcriptions that ended, tagged with app.transcription.outcome (Completed or the RecordingProblem) and app.recording.engine");

    /// <summary>Counts the end of the transcription after its save, from the state that the save stored.</summary>
    public static void CountTranscriptionEnd(Recording recording)
        => TranscriptionsEnded.Add(
            1,
            new KeyValuePair<string, object?>("app.transcription.outcome", recording.Status == RecordingStatus.Transcribed ? Completed : recording.Problem.ToString()),
            new KeyValuePair<string, object?>("app.recording.engine", recording.Engine.ToString()));
}
