namespace Recall.FunctionalTests.FunctionalTests.Recordings;

using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelProviders;
using Recall.FakeModelProvider;
using Recall.Server.Domain.ModelProviders;
using Recall.Server.Domain.ModelProviders.Clients;
using Recall.Server.Domain.ModelProviders.Dtos;
using Recall.Server.Domain.Recordings;
using Recall.Server.Domain.Recordings.Dtos;
using Recall.Server.Domain.Recordings.Jobs;
using Recall.Server.Domain.Recordings.Transcription;
using Recall.Server.Domain.Sessions.Content;
using Recall.Server.Domain.Sessions.Dtos;
using Recall.Server.Domain.Users;
using Recall.Server.Resources.Storage;
using Sessions;
using Serilog.Events;
using Shouldly;
using TestUtilities;

/// <summary>
/// The cloud engine against a local fake that speaks <c>POST /v1/audio/transcriptions</c> of OpenAI and Groq. The work audio is
/// written as the decoded WAV, so each test knows each sample that a provider must get.
/// </summary>
public partial class CloudTranscriptionTests : TestBase
{
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(60);

    private static IServiceProvider Services => TestingWebApplicationFactory.Instance.Services;

    private sealed class GuardedClients(ProviderLimits limits) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new ProviderReadGuard(limits.ForAudio(), TimeProvider.System)
        {
            InnerHandler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, ConnectCallback = ProviderAddressRule.ConnectAsync },
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    private static CloudTranscriptionEngine CloudEngine(long partBytes = 25_000_000, ProviderLimits? limits = null)
    {
        limits ??= new ProviderLimits();
        var options = Options.Create(new TranscriptionOptions { CloudPartBytes = partBytes });
        return new CloudTranscriptionEngine(new WorkAudio(options), new OpenAiCompatibleClient(new GuardedClients(limits), limits, TimeProvider.System), options);
    }

    private static TranscribeRecordingJob JobWith(ITranscriptionEngine engine)
        => new(Services.GetRequiredService<IServiceScopeFactory>(), [engine], Services.GetRequiredService<FileStore>(), Services.GetRequiredService<ModelDownloads>());

    private static short[] Speech(int samples, params (int From, int To)[] pauses)
    {
        var audio = new short[samples];
        for (var i = 0; i < samples; i++)
            audio[i] = (short)((i * 7919 % 2000) - 1000 + (i % 3 == 0 ? 0 : 1));
        foreach (var (from, to) in pauses)
            Array.Clear(audio, from, to - from);
        return audio;
    }

    private static byte[] PcmOf(short[] samples)
    {
        var bytes = new byte[samples.Length * AudioParts.BytesPerSample];
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * AudioParts.BytesPerSample), samples[i]);
        return bytes;
    }

    private static byte[] ReceivedPcm(FakeModelProvider fake)
        => fake.AudioFiles.SelectMany(file => file.Skip(AudioParts.WavHeaderBytes)).ToArray();

    private static long PartBytesFor(int samples) => AudioParts.WavHeaderBytes + ((long)samples * AudioParts.BytesPerSample);

    private async Task<CleanupScenario> ChosenAsync(ModelProviderKind kind = ModelProviderKind.OpenAiCompatible)
    {
        var scenario = await CleanupScenario.StartAsync(FactoryClient, kind, pickModel: false);
        scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
        var chose = await ChooseAsync(scenario.Client, scenario.Provider.Id);
        chose.StatusCode.ShouldBe(HttpStatusCode.OK, await chose.Content.ReadAsStringAsync());
        scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
        return scenario;
    }

    private static Task<HttpResponseMessage> ChooseAsync(HttpClient client, string? providerId, string? model = FakeModelProvider.TranscriptionModelId)
        => client.PutAsJsonAsync(ApiRoutes.ModelProviders.TranscriptionEngine, new { modelProviderId = providerId, model });

    private static async Task<TranscriptionEngineDto> EngineAsync(HttpClient client)
        => (await client.GetFromJsonAsync<TranscriptionEngineDto>(ApiRoutes.ModelProviders.TranscriptionEngine)).ShouldNotBeNull();

    /// <summary>The client must be signed in as <paramref name="owner"/>, the Member when it is null.</summary>
    private static async Task<RecordingDto> RecordingWithAudioAsync(CleanupScenario scenario, short[] samples, User? owner = null)
    {
        var session = await scenario.Client.AddSessionAsync();
        var recording = await scenario.Client.AddFinishedRecordingAsync(session.Id);
        var work = new MemoryStream(AudioParts.WavOf(PcmOf(samples)));
        await Services.GetRequiredService<FileStore>().WriteAsync(
            RecordingFiles.WorkAudio(RecordingScenario.RowOf(recording.Id, owner ?? scenario.Member)), work, CancellationToken.None);
        return recording;
    }

    private static Task RunCloudAsync(TranscribeRecordingJob job, CleanupScenario scenario, RecordingDto recording, User? owner = null, CancellationToken cancellationToken = default)
    {
        var user = owner ?? scenario.Member;
        return job.TranscribeRecordingInCloudAsync(recording.Id, user.Id, user.TenantId, cancellationToken).WaitAsync(TestLimit, CancellationToken.None);
    }

    /// <summary>The Admin gives the provider a key that the fake does not take, so each call of the fake answers 401.</summary>
    private static async Task GiveTheProviderAWrongKeyAsync(CleanupScenario scenario)
    {
        scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
        var list = (await scenario.Client.GetFromJsonAsync<ModelProviderListDto>(ApiRoutes.ModelProviders.Root)).ShouldNotBeNull();
        var provider = list.Items.Single(p => p.Id == scenario.Provider.Id);
        var updated = await scenario.Client.PutAsJsonAsync(ApiRoutes.ModelProviders.GetRecord(provider.Id), new
        {
            name = provider.Name,
            baseUrl = provider.BaseUrl,
            apiKey = CleanupScenario.NewKey(),
            model = provider.Model,
            makeActive = false,
            version = provider.Version,
        });
        updated.StatusCode.ShouldBe(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync());
        scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
    }

    private static async Task<string> PlainRawAsync(HttpClient client, string sessionId)
    {
        var session = await client.GetFromJsonAsync<SessionDto>(ApiRoutes.Sessions.GetRecord(sessionId));
        return ProseMirrorToPlainText.Render(session!.RawText);
    }

    private static async Task AudioStaysAsync(HttpClient client, RecordingDto recording)
        => (await client.GetAsync(ApiRoutes.Recordings.File(recording.Id, "audio.webm"))).StatusCode.ShouldBe(HttpStatusCode.OK);

    private static Task<long> JobsOfAsync(string wireName, string recordingId, string queueLike = "%") => JournalScenario.CountOutOfBandAsync(
        "SELECT count(*) FROM backwave_jobs WHERE wire_name = $kind AND queue LIKE $queue AND IFNULL(CAST(payload AS TEXT), '') LIKE $id",
        ("$kind", wireName), ("$queue", queueLike), ("$id", $"%{recordingId}%"));

    [Test]
    [Property("Rule", "REC-17")]
    public async Task the_engine_of_the_server_sends_a_recording_to_the_chosen_provider_and_saves_its_text()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));
        var job = ActivatorUtilities.CreateInstance<TranscribeRecordingJob>(Services);

        // Act
        await RunCloudAsync(job, scenario, recording);

        // Assert
        recording.Engine.ShouldBe(nameof(TranscriptionEngineKind.Cloud));
        (await JobsOfAsync(TranscribeRecordingJob.CloudWireName, recording.Id, "cleanup-%")).ShouldBe(1);
        (await JobsOfAsync("transcribe-recording", recording.Id)).ShouldBe(0);
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Transcribed));
        (await PlainRawAsync(scenario.Client, recording.SessionId)).ShouldBe("Part 1 heard 1.00 seconds.");
        scenario.Fake.AudioCalls.ShouldBe(1);
        await AudioStaysAsync(scenario.Client, recording);
    }

    [Test]
    public async Task a_transcription_in_parts_writes_no_information_line_for_each_chunk_and_counts_one_completed_end()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var recording = await RecordingWithAudioAsync(scenario, Speech(3 * Recording.SamplesPerSecond));
        var job = JobWith(CloudEngine(PartBytesFor(Recording.SamplesPerSecond)));
        using var trace = new OneTrace();

        // Act
        await RunCloudAsync(job, scenario, recording);

        // Assert
        trace.LogsAt(LogEventLevel.Information).Where(e => e.MessageTemplate.Text.StartsWith("Saved a chunk", StringComparison.Ordinal)).ShouldBeEmpty();
        scenario.Fake.AudioCalls.ShouldBeGreaterThan(1);
        trace.LogsAt(LogEventLevel.Warning).ShouldBeEmpty();
        var ended = trace.PointsOf("app.transcriptions.ended").ShouldHaveSingleItem();
        ended.Tags["app.transcription.outcome"].ShouldBe(RecordingMetrics.Completed);
    }

    [Test]
    public async Task a_failed_transcription_logs_a_warning_and_counts_its_problem_and_engine()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        await GiveTheProviderAWrongKeyAsync(scenario);
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));
        using var trace = new OneTrace();

        // Act
        await RunCloudAsync(ActivatorUtilities.CreateInstance<TranscribeRecordingJob>(Services), scenario, recording);

        // Assert
        trace.LogsAt(LogEventLevel.Warning).ShouldContain(e => e.Properties.ContainsKey("Problem") && e.Properties["Problem"].ToString() == nameof(RecordingProblem.ProviderRefused));
        var ended = trace.PointsOf("app.transcriptions.ended").ShouldHaveSingleItem();
        ended.Tags["app.transcription.outcome"].ShouldBe(nameof(RecordingProblem.ProviderRefused));
        ended.Tags["app.recording.engine"].ShouldBe(nameof(TranscriptionEngineKind.Cloud));
    }

    private sealed class StopAfterFirstPart(ITranscriptionEngine inner, CancellationTokenSource stop) : ITranscriptionEngine
    {
        public TranscriptionEngineKind Kind => inner.Kind;

        public bool IsReady => inner.IsReady;

        public async IAsyncEnumerable<TranscriptChunk> RunAsync(TranscriptionInput input, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var chunk in inner.RunAsync(input, cancellationToken))
            {
                yield return chunk;
                await stop.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    private sealed class ActBeforeFirstPartIsSaved(ITranscriptionEngine inner, Func<Task> act) : ITranscriptionEngine
    {
        public TranscriptionEngineKind Kind => inner.Kind;

        public bool IsReady => inner.IsReady;

        private bool _acted;

        public async IAsyncEnumerable<TranscriptChunk> RunAsync(TranscriptionInput input, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var chunk in inner.RunAsync(input, cancellationToken))
            {
                if (!_acted)
                    await act();
                _acted = true;
                yield return chunk;
            }
        }
    }

    [Test]
    [Property("Rule", "REC-22")]
    public async Task the_job_rows_hold_no_text_and_no_key_of_a_cloud_transcription()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        const string marker = "R11B-MARKER-heard-words";
        scenario.Fake.Behavior.Reply = marker;
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);

        // Assert
        (await PlainRawAsync(scenario.Client, recording.SessionId)).ShouldBe(marker);
        var jobs = await CleanupScenario.DumpOfTableAsync("backwave_jobs");
        jobs.ShouldContain(recording.Id);
        jobs.ShouldNotContain(marker);
        jobs.ShouldNotContain(scenario.ApiKey);
        (await CleanupScenario.DumpOfTableAsync("recordings")).ShouldNotContain(marker);
    }
}
