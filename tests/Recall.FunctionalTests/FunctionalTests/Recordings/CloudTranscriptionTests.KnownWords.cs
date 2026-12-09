namespace Recall.FunctionalTests.FunctionalTests.Recordings;

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Recall.Server.Domain.Recordings;
using Recall.Server.Domain.Recordings.Jobs;
using Shouldly;
using TestUtilities;

public partial class CloudTranscriptionTests
{
    private static async Task AddCorrectionAsync(HttpClient client, string term, params string[] mishearings)
    {
        var added = await client.PostAsJsonAsync(ApiRoutes.Corrections.Root, new { canonicalTerm = term, mishearings, hardReplace = false });
        added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
    }

    [Test]
    [Property("Rule", "REC-32")]
    public async Task each_part_takes_the_known_words_of_the_owner_as_its_prompt_and_raw_keeps_what_the_engine_heard()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        await AddCorrectionAsync(scenario.Client, "Radancy");
        await AddCorrectionAsync(scenario.Client, "Kubernetes", "cube a net is");
        scenario.Fake.Behavior.Reply = "I started at Radiancy today";
        const int partSamples = 2 * Recording.SamplesPerSecond;
        var recording = await RecordingWithAudioAsync(scenario, Speech(3 * Recording.SamplesPerSecond, (24_000, 24_800)));

        // Act
        await RunCloudAsync(JobWith(CloudEngine(PartBytesFor(partSamples))), scenario, recording);

        // Assert
        var prompts = scenario.Fake.AudioPrompts.ToArray();
        prompts.Length.ShouldBe(2);
        prompts.ShouldAllBe(prompt => prompt == "Kubernetes, Radancy");
        (await PlainRawAsync(scenario.Client, recording.SessionId)).ShouldBe("I started at Radiancy today\nI started at Radiancy today");
    }

    [Test]
    [Property("Rule", "REC-32")]
    public async Task a_part_of_an_owner_with_no_corrections_goes_with_no_prompt()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(ActivatorUtilities.CreateInstance<TranscribeRecordingJob>(Services), scenario, recording);

        // Assert
        scenario.Fake.AudioPrompts.ShouldHaveSingleItem().ShouldBeNull();
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-32")]
    public async Task a_model_that_refuses_a_prompt_gets_none_and_still_makes_the_text()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
        (await ChooseAsync(scenario.Client, scenario.Provider.Id, "gpt-4o-transcribe-diarize")).StatusCode.ShouldBe(HttpStatusCode.OK);
        scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
        await AddCorrectionAsync(scenario.Client, "Radancy");
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(ActivatorUtilities.CreateInstance<TranscribeRecordingJob>(Services), scenario, recording);

        // Assert
        scenario.Fake.AudioPrompts.ShouldHaveSingleItem().ShouldBeNull();
        scenario.Fake.AudioCalls.ShouldBe(1);
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-32")]
    public async Task the_prompt_holds_only_the_known_words_of_the_owner_and_none_of_another_person_of_the_tenant()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
        await AddCorrectionAsync(scenario.Client, "Zyntriqix");
        scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
        await AddCorrectionAsync(scenario.Client, "Radancy");
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(ActivatorUtilities.CreateInstance<TranscribeRecordingJob>(Services), scenario, recording);

        // Assert
        scenario.Fake.AudioPrompts.ShouldHaveSingleItem().ShouldBe("Radancy");
    }

    [Test]
    [Property("Rule", "REC-32")]
    public async Task the_prompt_of_each_owner_holds_only_their_own_known_words()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        await AddCorrectionAsync(scenario.Client, "Radancy");
        scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
        await AddCorrectionAsync(scenario.Client, "Zyntriqix");
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond), scenario.Admin);

        // Act
        await RunCloudAsync(ActivatorUtilities.CreateInstance<TranscribeRecordingJob>(Services), scenario, recording, owner: scenario.Admin);

        // Assert
        scenario.Fake.AudioPrompts.ShouldHaveSingleItem().ShouldBe("Zyntriqix");
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
    }

    [Test]
    [Property("Rule", "REC-32")]
    public async Task the_known_words_of_another_person_of_the_tenant_give_the_owner_no_prompt()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        scenario.Client.SignInAsAppUser(scenario.Admin.Identifier);
        await AddCorrectionAsync(scenario.Client, "Zyntriqix");
        scenario.Client.SignInAsAppUser(scenario.Member.Identifier);
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(ActivatorUtilities.CreateInstance<TranscribeRecordingJob>(Services), scenario, recording);

        // Assert
        scenario.Fake.AudioPrompts.ShouldHaveSingleItem().ShouldBeNull();
    }

    [Test]
    [Property("Rule", "REC-32")]
    public async Task a_provider_that_refuses_the_prompt_gets_the_part_again_with_none_and_the_rest_of_the_run_goes_with_none()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        await AddCorrectionAsync(scenario.Client, "Radancy");
        scenario.Fake.Behavior.RefusePrompt = true;
        const int partSamples = 2 * Recording.SamplesPerSecond;
        var recording = await RecordingWithAudioAsync(scenario, Speech(3 * Recording.SamplesPerSecond, (24_000, 24_800)));

        // Act
        await RunCloudAsync(JobWith(CloudEngine(PartBytesFor(partSamples))), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBeGreaterThan(1);
        scenario.Fake.AudioPrompts.ToArray().ShouldBe([null, null]);
        (await scenario.Client.GetRecordingAsync(recording.Id)).Status.ShouldBe(nameof(RecordingStatus.Transcribed));
        (await PlainRawAsync(scenario.Client, recording.SessionId)).Split('\n').Length.ShouldBe(2);
    }

    [Test]
    [Property("Rule", "REC-32")]
    public async Task a_wrong_key_with_known_words_sends_the_part_once_and_fails_the_recording_as_before()
    {
        // Arrange
        await using var scenario = await ChosenAsync();
        await AddCorrectionAsync(scenario.Client, "Radancy");
        await GiveTheProviderAWrongKeyAsync(scenario);
        var recording = await RecordingWithAudioAsync(scenario, Speech(Recording.SamplesPerSecond));

        // Act
        await RunCloudAsync(ActivatorUtilities.CreateInstance<TranscribeRecordingJob>(Services), scenario, recording);

        // Assert
        scenario.Fake.AudioCalls.ShouldBe(1);
        var read = await scenario.Client.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Failed));
        read.Problem.ShouldBe(nameof(RecordingProblem.ProviderRefused));
        await AudioStaysAsync(scenario.Client, recording);
    }
}
