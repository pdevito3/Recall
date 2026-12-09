namespace Recall.FunctionalTests.FunctionalTests.Recordings;

using Recall.FakeModelProvider;
using Recall.Server.Domain.ModelProviders.Clients;
using Recall.Server.Domain.Recordings;
using Recall.Server.Domain.Recordings.Transcription;
using Shouldly;

public partial class CloudTranscriptionTests
{
    [Test]
    [Property("Rule", "REC-18")]
    public async Task a_file_over_the_limit_goes_in_parts_whose_text_joins_once_in_order_with_no_gap()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int partSamples = 2 * Recording.SamplesPerSecond;
        var samples = Speech(5 * Recording.SamplesPerSecond, (24_000, 24_800));
        var recording = await RecordingWithAudioAsync(scenario, samples);

        // Act
        await RunCloudAsync(JobWith(CloudEngine(PartBytesFor(partSamples))), scenario, recording);

        // Assert
        var files = scenario.Fake.AudioFiles.ToArray();
        files.Length.ShouldBe(3);
        files.ShouldAllBe(file => file.Length <= PartBytesFor(partSamples));
        (files[0].Length - AudioParts.WavHeaderBytes).ShouldBe(24_400 * AudioParts.BytesPerSample);
        ReceivedPcm(scenario.Fake).ShouldBe(PcmOf(samples));
        var lines = (await PlainRawAsync(scenario.Client, recording.SessionId)).Split('\n');
        lines.Select(line => line.Split(' ')[1]).ShouldBe(["1", "2", "3"]);
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-18")]
    [Arguments(0, 1)]
    [Arguments(1, 2)]
    public async Task audio_at_the_limit_goes_in_one_part_and_one_sample_more_goes_in_two(int extraSamples, int calls)
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int partSamples = 3 * Recording.SamplesPerSecond;
        scenario.Fake.Behavior.MaxAudioBytes = PartBytesFor(partSamples);
        var samples = Speech(partSamples + extraSamples);
        var recording = await RecordingWithAudioAsync(scenario, samples);

        // Act
        await RunCloudAsync(JobWith(CloudEngine(PartBytesFor(partSamples))), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBe(calls);
        ReceivedPcm(scenario.Fake).ShouldBe(PcmOf(samples));
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-18")]
    public async Task the_default_part_holds_two_minutes_and_fits_the_25_mb_that_openai_and_groq_take()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var maxSamples = AudioParts.MaxSamplesIn(new TranscriptionOptions().CloudPartBytes);
        var samples = Speech((int)maxSamples + 1);
        var recording = await RecordingWithAudioAsync(scenario, samples);

        // Act
        await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);

        // Assert
        scenario.Fake.Behavior.MaxAudioBytes.ShouldBe(25_000_000);
        scenario.Fake.AudioCalls.ShouldBe(7);
        scenario.Fake.AudioFiles.ShouldAllBe(file => file.Length <= PartBytesFor(120 * Recording.SamplesPerSecond));
        ReceivedPcm(scenario.Fake).ShouldBe(PcmOf(samples));
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-18")]
    public async Task a_lease_that_comes_back_between_parts_sends_and_saves_each_part_once()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int partSamples = Recording.SamplesPerSecond;
        var samples = Speech(3 * partSamples, (12_000, 12_800), (28_000, 28_800));
        var recording = await RecordingWithAudioAsync(scenario, samples);
        using var stop = new CancellationTokenSource();
        await Should.ThrowAsync<OperationCanceledException>(
            () => RunCloudAsync(JobWith(new StopAfterFirstPart(CloudEngine(PartBytesFor(partSamples)), stop)), scenario, recording, cancellationToken: stop.Token));
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribing));

        // Act
        await RunCloudAsync(JobWith(CloudEngine(PartBytesFor(partSamples))), scenario, recording);

        // Assert
        ReceivedPcm(scenario.Fake).ShouldBe(PcmOf(samples));
        var lines = (await PlainRawAsync(scenario.Client, recording.SessionId)).Split('\n');
        var parts = scenario.Fake.AudioFiles.Count;
        parts.ShouldBeGreaterThanOrEqualTo(3);
        lines.Select(line => line.Split(' ')[1]).ShouldBe(Enumerable.Range(1, parts).Select(part => part.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    private static double HeardSeconds(string line) => double.Parse(line.Split(' ')[3], System.Globalization.CultureInfo.InvariantCulture);

    [Test]
    [Property("Rule", "REC-18")]
    public async Task a_model_with_an_output_limit_of_2000_tokens_hears_each_word_of_13_minutes_of_fast_speech()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Fake.Behavior.AudioOutputTokens = 2_000;
        var samples = Speech((int)AudioParts.MaxSamplesIn(new TranscriptionOptions().CloudPartBytes) + 1);
        var recording = await RecordingWithAudioAsync(scenario, samples);

        // Act
        await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);

        // Assert
        ReceivedPcm(scenario.Fake).ShouldBe(PcmOf(samples));
        var lines = (await PlainRawAsync(scenario.Client, recording.SessionId)).Split('\n');
        lines.ShouldAllBe(line => line.EndsWith(" seconds.") && !line.Contains(" of "));
        lines.Sum(HeardSeconds).ShouldBe((double)samples.Length / Recording.SamplesPerSecond, lines.Length * 0.01);
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-18")]
    public async Task a_cut_answer_is_never_saved_and_the_rest_of_the_run_goes_in_halves()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int outputTokens = (int)(10 * FakeModelProvider.TokensPerSecond);
        scenario.Fake.Behavior.AudioOutputTokens = outputTokens;
        var samples = Speech(30 * Recording.SamplesPerSecond);
        var recording = await RecordingWithAudioAsync(scenario, samples);
        var engine = CloudEngine(PartBytesFor(16 * Recording.SamplesPerSecond), new ProviderLimits { AudioOutputTokens = outputTokens });

        // Act
        await RunCloudAsync(JobWith(engine), scenario, recording);

        // Assert
        var lines = (await PlainRawAsync(scenario.Client, recording.SessionId)).Split('\n');
        lines.ShouldAllBe(line => line.EndsWith(" seconds.") && !line.Contains(" of "));
        lines.Sum(HeardSeconds).ShouldBe(30, lines.Length * 0.01);
        scenario.Fake.AudioCalls.ShouldBe(lines.Length + 1);
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-19")]
    public async Task a_cut_answer_of_a_short_part_fails_the_recording_with_its_reason_and_keeps_the_audio()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Fake.Behavior.AudioOutputTokens = 1;
        var recording = await RecordingWithAudioAsync(scenario, Speech(5 * Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(JobWith(CloudEngine(limits: new ProviderLimits { AudioOutputTokens = 1 })), scenario, recording);

        // Assert
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Failed));
        read.Problem.ShouldBe(nameof(RecordingProblem.ProviderBadAnswer));
        (await PlainRawAsync(scenario.Client, recording.SessionId)).ShouldBeEmpty();
        await AudioStaysAsync(scenario.Client, recording);
    }

    [Test]
    [Property("Rule", "REC-18")]
    public async Task a_quiet_end_of_the_window_leaves_a_last_part_of_at_least_one_second()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int partSamples = 10 * Recording.SamplesPerSecond;
        var samples = Speech(partSamples + 400, (partSamples - AudioParts.FrameSamples, partSamples));
        var recording = await RecordingWithAudioAsync(scenario, samples);

        // Act
        await RunCloudAsync(JobWith(CloudEngine(PartBytesFor(partSamples))), scenario, recording);

        // Assert
        var files = scenario.Fake.AudioFiles.ToArray();
        files.Length.ShouldBe(2);
        files.ShouldAllBe(file => file.Length >= PartBytesFor(Recording.SamplesPerSecond) && file.Length <= PartBytesFor(partSamples));
        ReceivedPcm(scenario.Fake).ShouldBe(PcmOf(samples));
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-18")]
    public async Task a_part_of_a_second_run_with_other_cuts_joins_only_where_the_saved_text_ends()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var samples = Speech(4 * Recording.SamplesPerSecond, (20_000, 20_800), (44_000, 44_800));
        var recording = await RecordingWithAudioAsync(scenario, samples);
        var engine = new ActBeforeFirstPartIsSaved(CloudEngine(PartBytesFor(3 * Recording.SamplesPerSecond)), async () =>
        {
            using var stop = new CancellationTokenSource();
            var second = JobWith(new StopAfterFirstPart(CloudEngine(PartBytesFor(2 * Recording.SamplesPerSecond)), stop));
            await Should.ThrowAsync<OperationCanceledException>(() => RunCloudAsync(second, scenario, recording, cancellationToken: stop.Token));
        });

        // Act
        await RunCloudAsync(JobWith(engine), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBe(2);
        var lines = (await PlainRawAsync(scenario.Client, recording.SessionId)).Split('\n');
        lines.Length.ShouldBe(1);
        lines[0].ShouldStartWith("Part 2 heard");
    }
}
