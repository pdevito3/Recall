namespace Recall.FunctionalTests.FunctionalTests.Recordings;

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ModelProviders;
using Recall.FakeModelProvider;
using Recall.Server.Domain.ModelProviders.Clients;
using Recall.Server.Domain.Recordings;
using Recall.Server.Domain.Recordings.Jobs;
using Recall.Server.Resources.Jobs;
using Shouldly;
using TestUtilities;

public partial class CloudTranscriptionTests
{
    [Test]
    [Property("Rule", "REC-19")]
    [Arguments(401, nameof(RecordingProblem.ProviderRefused))]
    [Arguments(400, nameof(RecordingProblem.ProviderRefused))]
    [Arguments(413, nameof(RecordingProblem.ProviderRefused))]
    public async Task a_refusal_fails_the_recording_with_its_reason_and_keeps_the_audio(int status, string problem)
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Fake.Behavior.Mode = FakeMode.Status;
        scenario.Fake.Behavior.Status = status;
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);

        // Assert
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Failed));
        read.Problem.ShouldBe(problem);
        read.ProblemText.ShouldNotBeNullOrWhiteSpace();
        read.ProblemText!.ShouldNotContain(scenario.ApiKey);
        await AudioStaysAsync(scenario.Client, recording);
    }

    [Test]
    [Property("Rule", "REC-19")]
    public async Task an_answer_that_is_not_json_fails_the_recording_and_keeps_the_audio()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Fake.Behavior.Mode = FakeMode.BadJson;
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);

        // Assert
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Failed));
        read.Problem.ShouldBe(nameof(RecordingProblem.ProviderBadAnswer));
        await AudioStaysAsync(scenario.Client, recording);
    }

    [Test]
    [Property("Rule", "REC-19")]
    [Arguments(429)]
    [Arguments(503)]
    [Arguments(408)]
    public async Task a_busy_provider_leaves_the_recording_waiting_and_the_next_try_goes_on(int status)
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Fake.Behavior.Mode = FakeMode.Status;
        scenario.Fake.Behavior.Status = status;
        scenario.Fake.Behavior.AudioFaultCalls = 1;
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));
        var job = JobWith(CloudEngine());

        // Act
        await Should.ThrowAsync<JobSafeTextException>(() => RunCloudAsync(job, scenario, recording));
        var waiting = await scenario.Client.GetRecordingAsync(recording.Id);
        await RunCloudAsync(job, scenario, recording);

        // Assert
        waiting.Status.ShouldBe(nameof(RecordingStatus.Received));
        waiting.Problem.ShouldBe(nameof(RecordingProblem.ProviderUnavailable));
        waiting.ProblemText.ShouldNotBeNullOrWhiteSpace();
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
        (await PlainRawAsync(scenario.Client, recording.SessionId)).Split('\n').Length.ShouldBe(1);
        await AudioStaysAsync(scenario.Client, recording);
    }

    [Test]
    [Property("Rule", "REC-19")]
    [Arguments(true)]
    [Arguments(false)]
    public async Task a_hung_provider_ends_at_its_limit_and_leaves_the_recording_waiting(bool idleLimit)
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Fake.Behavior.Mode = FakeMode.Hold;
        scenario.Fake.Behavior.DelayMs = 120_000;
        var limits = idleLimit
            ? new ProviderLimits { AudioIdle = TimeSpan.FromSeconds(1) }
            : new ProviderLimits { AudioCall = TimeSpan.FromSeconds(1) };
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));
        var firstTry = JobWith(CloudEngine(limits: limits));

        // Act
        await Should.ThrowAsync<JobSafeTextException>(() => RunCloudAsync(firstTry, scenario, recording));
        var waiting = await scenario.Client.GetRecordingAsync(recording.Id);
        scenario.Fake.Behavior.Mode = FakeMode.Normal;
        await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);

        // Assert
        waiting.Status.ShouldBe(nameof(RecordingStatus.Received));
        waiting.Problem.ShouldBe(nameof(RecordingProblem.ProviderUnavailable));
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-19")]
    public async Task a_provider_that_never_answers_ends_failed_with_its_reason_and_not_stuck()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Fake.Behavior.Mode = FakeMode.Status;
        scenario.Fake.Behavior.Status = 503;
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));
        var job = JobWith(CloudEngine());

        // Act
        for (var attempt = 0; attempt < Recording.MaxAttemptsWithoutProgress; attempt++)
            await Should.ThrowAsync<JobSafeTextException>(() => RunCloudAsync(job, scenario, recording));
        await RunCloudAsync(job, scenario, recording);

        // Assert
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Failed));
        read.Problem.ShouldBe(nameof(RecordingProblem.ProviderUnavailable));
        scenario.Fake.AudioCalls.ShouldBe(Recording.MaxAttemptsWithoutProgress);
        await AudioStaysAsync(scenario.Client, recording);
    }

    [Test]
    [Property("Rule", "REC-20")]
    public async Task a_retry_of_a_recording_whose_cloud_job_has_not_ended_queues_no_second_job()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        var retry = await scenario.Client.PostAsync(ApiRoutes.Recordings.Retry(recording.Id), null);

        // Assert
        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JobsOfAsync(TranscribeRecordingJob.CloudWireName, recording.Id)).ShouldBe(1);
    }

    [Test]
    [Property("Rule", "REC-19")]
    public async Task a_key_that_the_server_cannot_read_fails_with_its_reason_and_sends_no_audio()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        await CleanupScenario.SetProtectedKeyAsync(scenario.Provider.Id, CleanupScenario.ProtectedKeyUnderAnotherRing());
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(JobWith(CloudEngine()), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBe(0);
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Failed));
        read.Problem.ShouldBe(nameof(RecordingProblem.ProviderKeyUnreadable));
        await AudioStaysAsync(scenario.Client, recording);
    }

    [Test]
    [Property("Rule", "REC-19")]
    public void a_provider_that_is_down_for_half_an_hour_fails_no_recording()
    {
        // Arrange
        var registration = Services.GetRequiredService<BackWave.Jobs.JobRegistry>().Registrations.Single(r => r.WireName == TranscribeRecordingJob.CloudWireName);

        // Act
        // The claim after the last try fails the Recording with no call, so the tries span one wait fewer than their count.
        var waits = registration.Retry.ShouldNotBeNull().BackoffByAttempt.Take(Recording.MaxAttemptsWithoutProgress - 1).ToArray();

        // Assert
        waits.Aggregate(TimeSpan.Zero, (sum, wait) => sum + wait).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMinutes(30));
    }
}
