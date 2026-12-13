namespace Recall.FunctionalTests.FunctionalTests.Recordings;

using System.Net;
using ModelProviders;
using Recall.FakeModelProvider;
using Recall.Server.Domain.ModelProviders;
using Recall.Server.Domain.ModelProviders.Dtos;
using Recall.Server.Domain.Recordings;
using Recall.Server.Domain.Recordings.Transcription;
using Sessions;
using Shouldly;
using TestUtilities;

public partial class CloudTranscriptionTests
{
    [Test]
    [Property("Rule", "REC-21")]
    public async Task an_admin_who_ends_the_choice_during_a_run_stops_the_next_part_and_the_local_engine_goes_on()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int partSamples = Recording.SamplesPerSecond;
        var recording = await RecordingWithAudioAsync(scenario, Speech(3 * partSamples, (12_000, 12_800), (28_000, 28_800)));
        var engine = new ActBeforeFirstPartIsSaved(CloudEngine(PartBytesFor(partSamples)), async () =>
        {
            scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
            (await ChooseAsync(scenario.Client, null, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
            scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
        });

        // Act
        await RunCloudAsync(JobWith(engine), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBe(1);
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Engine.ShouldBe(nameof(TranscriptionEngineKind.Local));
        read.Status.ShouldBe(nameof(RecordingStatus.Received));
        (await PlainRawAsync(scenario.Client, recording.SessionId)).ShouldStartWith("Part 1 heard");
        (await JobsOfAsync("transcribe-recording", recording.Id)).ShouldBeGreaterThan(0);
    }

    [Test]
    [Property("Rule", "REC-17")]
    public async Task a_new_choice_during_a_run_takes_the_next_part_and_the_text_joins_once()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int partSamples = Recording.SamplesPerSecond;
        var samples = Speech(3 * partSamples, (12_000, 12_800), (28_000, 28_800));
        var recording = await RecordingWithAudioAsync(scenario, samples);
        var engine = new ActBeforeFirstPartIsSaved(CloudEngine(PartBytesFor(partSamples)), async () =>
        {
            scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
            (await ChooseAsync(scenario.Client, scenario.Provider.Id)).StatusCode.ShouldBe(HttpStatusCode.OK);
            scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
        });

        // Act
        await RunCloudAsync(JobWith(engine), scenario, recording);

        // Assert
        ReceivedPcm(scenario.Fake).ShouldBe(PcmOf(samples));
        var parts = scenario.Fake.AudioFiles.Count;
        var lines = (await PlainRawAsync(scenario.Client, recording.SessionId)).Split('\n');
        lines.Select(line => line.Split(' ')[1]).ShouldBe(Enumerable.Range(1, parts).Select(part => part.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-21")]
    public async Task with_no_provider_that_takes_audio_the_local_engine_stays_and_says_why()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient, ModelProviderKind.Anthropic);

        // Act
        var engine = await EngineAsync(scenario.Client);
        var session = await scenario.Client.AddSessionAsync();
        var recording = await scenario.Client.AddFinishedRecordingAsync(session.Id);
        scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
        var choose = await ChooseAsync(scenario.Client, scenario.Provider.Id);

        // Assert
        engine.Engine.ShouldBe(nameof(TranscriptionEngineKind.Local));
        engine.Reason.ShouldBe(nameof(TranscriptionEngineReason.NoProviderTakesAudio));
        engine.Text.ShouldContain("Anthropic and Bedrock take no audio");
        recording.Engine.ShouldBe(nameof(TranscriptionEngineKind.Local));
        // A sweep of a test that runs at the same time can queue one more job of the local engine.
        (await JobsOfAsync("transcribe-recording", recording.Id)).ShouldBeGreaterThan(0);
        choose.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Test]
    [Property("Rule", "REC-21")]
    public async Task a_provider_that_takes_audio_but_is_not_chosen_leaves_the_local_engine()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient, ModelProviderKind.OpenAiCompatible, pickModel: false);

        // Act
        var engine = await EngineAsync(scenario.Client);

        // Assert
        engine.Engine.ShouldBe(nameof(TranscriptionEngineKind.Local));
        engine.Reason.ShouldBe(nameof(TranscriptionEngineReason.NoProviderChosen));
        engine.ModelProviderId.ShouldBeNull();
    }

    [Test]
    [Property("Rule", "REC-17")]
    public async Task a_member_sees_the_chosen_provider_and_cannot_choose_one()
    {
        // Arrange
        await using var scenario = await ChosenAsync();

        // Act
        var engine = await EngineAsync(scenario.Client);
        var choose = await ChooseAsync(scenario.Client, null);

        // Assert
        engine.Engine.ShouldBe(nameof(TranscriptionEngineKind.Cloud));
        engine.ModelProviderId.ShouldBe(scenario.Provider.Id);
        engine.Model.ShouldBe(FakeModelProvider.TranscriptionModelId);
        choose.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Test]
    [Property("Rule", "REC-21")]
    public async Task a_choice_that_ends_before_the_job_runs_keeps_the_audio_on_the_server()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));
        scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
        (await ChooseAsync(scenario.Client, null, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        scenario.Client.SignInAsAppUser(scenario.Member.Identifier);

        // Act
        await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBe(0);
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Engine.ShouldBe(nameof(TranscriptionEngineKind.Local));
        read.Status.ShouldBe(nameof(RecordingStatus.Received));
        // A sweep of a test that runs at the same time can queue one more job of the local engine.
        (await JobsOfAsync("transcribe-recording", recording.Id)).ShouldBeGreaterThan(0);
    }

    private sealed class LocalEngineThatMustNotRun : ITranscriptionEngine
    {
        public TranscriptionEngineKind Kind => TranscriptionEngineKind.Local;

        public bool IsReady => true;

        public IAsyncEnumerable<TranscriptChunk> RunAsync(TranscriptionInput input, CancellationToken cancellationToken)
            => throw new InvalidOperationException("A local job must not run on a Recording of the cloud engine.");
    }

    [Test]
    [Property("Rule", "REC-21")]
    public async Task a_job_of_the_other_engine_leaves_the_recording_alone()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));
        var local = JobWith(new LocalEngineThatMustNotRun());

        // Act
        await local.TranscribeRecordingAsync(recording.Id, scenario.Member.Id, scenario.Member.TenantId, CancellationToken.None).WaitAsync(TestLimit);

        // Assert
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Received));
        read.Engine.ShouldBe(nameof(TranscriptionEngineKind.Cloud));
        (await PlainRawAsync(scenario.Client, recording.SessionId)).ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "REC-17")]
    public async Task a_new_model_of_the_same_provider_during_a_run_takes_the_next_part()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int partSamples = Recording.SamplesPerSecond;
        const string newModel = "fake-transcribe-2";
        var samples = Speech(3 * partSamples, (12_000, 12_800), (28_000, 28_800));
        var recording = await RecordingWithAudioAsync(scenario, samples);
        var engine = new ActBeforeFirstPartIsSaved(CloudEngine(PartBytesFor(partSamples)), async () =>
        {
            scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
            (await ChooseAsync(scenario.Client, scenario.Provider.Id, newModel)).StatusCode.ShouldBe(HttpStatusCode.OK);
            scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
        });

        // Act
        await RunCloudAsync(JobWith(engine), scenario, recording);

        // Assert
        var models = scenario.Fake.AudioModels.ToArray();
        models[0].ShouldBe(FakeModelProvider.TranscriptionModelId);
        models.Skip(1).ShouldAllBe(model => model == newModel);
        models.Length.ShouldBeGreaterThan(1);
        ReceivedPcm(scenario.Fake).ShouldBe(PcmOf(samples));
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-17")]
    public async Task a_new_key_of_the_same_provider_during_a_run_takes_the_next_part()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const int partSamples = Recording.SamplesPerSecond;
        var recording = await RecordingWithAudioAsync(scenario, Speech(3 * partSamples, (12_000, 12_800), (28_000, 28_800)));
        var engine = new ActBeforeFirstPartIsSaved(CloudEngine(PartBytesFor(partSamples)), () => GiveTheProviderAWrongKeyAsync(scenario));

        // Act
        await RunCloudAsync(JobWith(engine), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBe(2);
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Failed));
        read.Problem.ShouldBe(nameof(RecordingProblem.ProviderRefused));
        (await PlainRawAsync(scenario.Client, recording.SessionId)).ShouldStartWith("Part 1 heard");
    }

    [Test]
    [Property("Rule", "REC-21")]
    public async Task a_part_that_arrives_after_the_hand_over_to_the_local_engine_is_not_saved()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));
        var engine = new ActBeforeFirstPartIsSaved(CloudEngine(), async () =>
        {
            scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
            (await ChooseAsync(scenario.Client, null, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
            scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
            await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);
        });

        // Act
        await RunCloudAsync(JobWith(engine), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBe(1);
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Engine.ShouldBe(nameof(TranscriptionEngineKind.Local));
        read.Status.ShouldBe(nameof(RecordingStatus.Received));
        (await PlainRawAsync(scenario.Client, recording.SessionId)).ShouldBeEmpty();
    }
}
