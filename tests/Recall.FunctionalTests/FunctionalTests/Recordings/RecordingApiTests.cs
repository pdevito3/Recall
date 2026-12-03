namespace Recall.FunctionalTests.FunctionalTests.Recordings;

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using BackWave.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Recall.Server.Databases;
using Recall.Server.Domain.Recordings;
using Recall.Server.Domain.Recordings.Dtos;
using Recall.Server.Domain.Recordings.Features;
using Recall.Server.Domain.Recordings.Transcription;
using Recall.Server.Domain.Tenants;
using Recall.Server.Resources.Jobs;
using Recall.Server.Resources.Storage;
using Serilog.Events;
using Sessions;
using Shouldly;
using TestUtilities;

public class RecordingApiTests : TestBase
{
    private static FileStore Store => TestingWebApplicationFactory.Instance.Services.GetRequiredService<FileStore>();

    private async Task<(string SessionId, Recall.Server.Domain.Users.User Admin, Recall.Server.Domain.Users.User Member)> SignedInWithSessionAsync()
    {
        var (admin, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(admin.Identifier);
        var session = await FactoryClient.AddSessionAsync();
        return (session.Id, admin, member);
    }


    [Test]
    [Property("Rule", "REC-1")]
    public async Task a_replay_of_the_create_gives_the_same_recording()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var first = await FactoryClient.AddRecordingAsync(sessionId, clientRecordingId: "device-1");

        // Act
        var replay = await FactoryClient.PostAsJsonAsync(ApiRoutes.Recordings.OfSession(sessionId), new { clientRecordingId = "device-1", format = "Webm" });

        // Assert
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await replay.Content.ReadFromJsonAsync<RecordingDto>())!.Id.ShouldBe(first.Id);
    }

    [Test]
    [Property("Rule", "REC-11")]
    public async Task a_delete_that_races_a_slice_write_never_gives_a_server_error()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var slices = Enumerable.Range(0, 24).Select(i => (byte[])[0x1A, 0x45, 0xDF, 0xA3, (byte)i, 1, 2, 3]).ToList();
        var answers = new List<HttpStatusCode>();

        // Act
        for (var round = 0; round < 12; round++)
        {
            var recording = await FactoryClient.AddRecordingAsync(sessionId);
            var writes = slices.Select((slice, index) => FactoryClient.PutSliceAsync(recording.Id, index, slice)).ToList();
            await Task.Delay(round % 4);
            var delete = await FactoryClient.DeleteAsync(ApiRoutes.Recordings.GetRecord(recording.Id));
            answers.AddRange((await Task.WhenAll(writes)).Select(response => response.StatusCode));
            delete.EnsureSuccessStatusCode();
        }

        // Assert
        answers.ShouldNotContain(HttpStatusCode.InternalServerError);
        answers.ShouldContain(HttpStatusCode.NotFound);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ReportHalted")]
    private static extern void ReportHalted(BackWaveHealth health, string workerGroup, string pump, int groupPumpCount, Exception exception);

    [Test]
    [Property("Rule", "REC-14")]
    [Arguments(JobHosting.TranscriptionQueue, true)]
    [Arguments(JobHosting.SystemQueue, false)]
    public async Task the_status_says_that_the_jobs_stopped_only_when_the_group_that_makes_text_stopped(string group, bool stopped)
    {
        // Arrange
        var (_, owner, _) = await SignedInWithSessionAsync();
        var services = TestingWebApplicationFactory.Instance.Services;
        var health = new BackWaveHealth();
        var status = new JobHostStatus(health);
        ReportHalted(health, group, "pump", 1, new InvalidOperationException());
        await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateJournalScope(new JournalOwner(owner.Id, owner.TenantId));
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var modelStore = scope.ServiceProvider.GetRequiredService<ModelStore>();

        // Act
        var read = await new GetTranscriptionStatus.Handler(dbContext, status, modelStore).Handle(new GetTranscriptionStatus.Query(), CancellationToken.None);

        // Assert
        read.JobsStopped.ShouldBe(stopped);
        read.JobsStoppedText.ShouldBe(stopped ? GetTranscriptionStatus.JobsStoppedText : null);
    }

    [Test]
    [Property("Rule", "REC-7")]
    public async Task a_retry_on_a_full_disk_says_that_the_disk_is_full_and_works_after_space_is_free()
    {
        // Arrange
        var (sessionId, owner, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);
        var services = TestingWebApplicationFactory.Instance.Services;
        await using (var scope = services.GetRequiredService<IServiceScopeFactory>().CreateJournalScope(new JournalOwner(owner.Id, owner.TenantId)))
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await dbContext.Recordings.SingleAsync(r => r.Id == recording.Id);
            row.Fail(RecordingProblem.EngineKilled);
            await dbContext.SaveChangesAsync();
        }

        var failingSaves = TestingWebApplicationFactory.Instance.FailingSaves;
        failingSaves.FillDisk(recording.Id);

        // Act
        var full = await FactoryClient.PostAsync(ApiRoutes.Recordings.Retry(recording.Id), null);
        var problem = await full.Content.ReadFromJsonAsync<ProblemDetails>();
        var afterFull = await FactoryClient.GetFromJsonAsync<RecordingDto>(ApiRoutes.Recordings.GetRecord(recording.Id));
        failingSaves.FreeDisk(recording.Id);
        var retry = await FactoryClient.PostAsync(ApiRoutes.Recordings.Retry(recording.Id), null);
        var afterRetry = await FactoryClient.GetFromJsonAsync<RecordingDto>(ApiRoutes.Recordings.GetRecord(recording.Id));

        // Assert
        full.StatusCode.ShouldBe(HttpStatusCode.InsufficientStorage);
        problem!.Title.ShouldBe("The disk of the server is full.");
        problem.Detail.ShouldNotBeNull().ShouldContain("free some space");
        afterFull!.Status.ShouldBe(nameof(RecordingStatus.Failed));
        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        afterRetry!.Status.ShouldNotBe(nameof(RecordingStatus.Failed));
    }

    [Test]
    [Property("Rule", "REC-14")]
    public async Task a_read_of_a_waiting_recording_says_that_the_jobs_stopped()
    {
        // Arrange
        var (sessionId, owner, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);
        var services = TestingWebApplicationFactory.Instance.Services;
        var stopped = new JobHostStatus(services.GetRequiredService<BackWaveHealth>());
        stopped.ReportStartFault(new InvalidOperationException());
        await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateJournalScope(new JournalOwner(owner.Id, owner.TenantId));
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var modelStore = scope.ServiceProvider.GetRequiredService<ModelStore>();

        // Act
        var read = await new GetRecording.Handler(dbContext, modelStore, stopped).Handle(new GetRecording.Query(recording.Id), CancellationToken.None);
        var list = await new GetSessionRecordings.Handler(dbContext, modelStore, stopped).Handle(new GetSessionRecordings.Query(sessionId), CancellationToken.None);

        // Assert
        read.ProblemText.ShouldBe(GetTranscriptionStatus.JobsStoppedText);
        list.Single().ProblemText.ShouldBe(GetTranscriptionStatus.JobsStoppedText);
    }

    [Test]
    public async Task a_disk_fault_on_a_live_recording_stays_a_fault()
    {
        // Arrange
        var (sessionId, owner, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);
        var root = Path.Combine(Path.GetTempPath(), $"recall_not_a_folder_{Guid.CreateVersion7():N}");
        await File.WriteAllBytesAsync(root, [1]);
        var services = TestingWebApplicationFactory.Instance.Services;
        await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateJournalScope(new JournalOwner(owner.Id, owner.TenantId));
        var handler = new StoreRecordingSlice.Handler(
            scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            new FileStore(Options.Create(new FileStoreOptions { Root = root })));

        try
        {
            // Act
            var write = () => handler.Handle(new StoreRecordingSlice.Command(recording.Id, 0, [0x1A, 0x45, 0xDF, 0xA3, 1, 2, 3, 4]), CancellationToken.None);

            // Assert
            await Should.ThrowAsync<IOException>(write);
        }
        finally
        {
            File.Delete(root);
        }
    }

    [Test]
    [Arguments("Exe")]
    [Arguments("Webm,Mp4")]
    [Arguments("1")]
    [Arguments("0")]
    [Arguments(" Webm ")]
    [Arguments("webm")]
    public async Task a_format_that_is_not_the_exact_name_is_refused(string format)
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();

        // Act
        var response = await FactoryClient.PostAsJsonAsync(ApiRoutes.Recordings.OfSession(sessionId), new { clientRecordingId = "x", format });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Test]
    [Arguments("Webm")]
    [Arguments("Mp4")]
    public async Task each_exact_format_name_is_stored(string format)
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();

        // Act
        var response = await FactoryClient.PostAsJsonAsync(ApiRoutes.Recordings.OfSession(sessionId), new { clientRecordingId = "x", format });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await response.Content.ReadFromJsonAsync<RecordingDto>())!.Format.ShouldBe(format);
    }

    [Test]
    [Property("Rule", "REC-2")]
    public async Task a_slice_repeated_and_out_of_order_stores_the_bytes_of_the_source()
    {
        // Arrange
        var (sessionId, admin, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);
        var second = RecordingScenario.Bytes(5, 2);

        // Act
        (await FactoryClient.PutSliceAsync(recording.Id, 1, second)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await FactoryClient.PutSliceAsync(recording.Id, 0, RecordingScenario.WebmStart)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await FactoryClient.PutSliceAsync(recording.Id, 1, second)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var finish = await FactoryClient.FinishAsync(recording.Id, 2, RecordingScenario.WebmStart.Length + second.Length);

        // Assert
        finish.StatusCode.ShouldBe(HttpStatusCode.OK);
        var finished = await FactoryClient.GetRecordingAsync(recording.Id);
        finished.Status.ShouldBe(nameof(RecordingStatus.Received));
        finished.HighestStoredSlice.ShouldBe(1);
        finished.ByteLength.ShouldBe(RecordingScenario.WebmStart.Length + second.Length);
        RecordingScenario.StoredAudio(finished.Id, admin).ShouldBe([.. RecordingScenario.WebmStart, .. second]);
    }

    [Test]
    public async Task an_upload_logs_its_slices_below_information_and_one_line_with_the_count_at_its_finish()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);
        var second = RecordingScenario.Bytes(5, 2);

        // Act
        await FactoryClient.PutSliceAsync(recording.Id, 0, RecordingScenario.WebmStart);
        await FactoryClient.PutSliceAsync(recording.Id, 1, second);
        (await FactoryClient.FinishAsync(recording.Id, 2, RecordingScenario.WebmStart.Length + second.Length)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Assert
        var logs = TestingWebApplicationFactory.Instance.CapturedLogs;
        IReadOnlyList<LogEvent> RequestLogs() => logs.Holding(recording.Id)
            .Where(line => line.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal)).ToList();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (RequestLogs().Count < 4 && DateTime.UtcNow < deadline)
            await Task.Delay(50);
        RequestLogs()
            .Where(line => line.Properties["RequestPath"].ToString().Contains("/slices/", StringComparison.Ordinal))
            .Select(line => line.Level)
            .ShouldBe([LogEventLevel.Debug, LogEventLevel.Debug]);
        logs.Holding(recording.Id)
            .Where(line => line.Level >= LogEventLevel.Information && !line.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal))
            .Select(line => line.RenderMessage(CultureInfo.InvariantCulture))
            .ShouldContain($"Finished the upload of recording \"{recording.Id}\": 2 slices, {RecordingScenario.WebmStart.Length + second.Length} bytes");
        logs.Holding(recording.Id)
            .Where(line => line.MessageTemplate.Text.StartsWith("Stored slice", StringComparison.Ordinal) && line.Level >= LogEventLevel.Information)
            .ShouldBeEmpty();
    }

    [Test]
    public async Task a_stored_slice_does_not_change()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);
        await FactoryClient.PutSliceAsync(recording.Id, 1, RecordingScenario.Bytes(5, 2));

        // Act
        var other = await FactoryClient.PutSliceAsync(recording.Id, 1, RecordingScenario.Bytes(5, 3));

        // Assert
        other.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await FactoryClient.GetRecordingAsync(recording.Id)).ByteLength.ShouldBe(5);
    }

    [Test]
    [Property("Rule", "REC-3")]
    public async Task a_finish_with_a_gap_is_a_conflict_and_the_stored_slices_show_what_to_send()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);
        await FactoryClient.PutSliceAsync(recording.Id, 0, RecordingScenario.WebmStart);
        await FactoryClient.PutSliceAsync(recording.Id, 2, RecordingScenario.Bytes(3));

        // Act
        var finish = await FactoryClient.FinishAsync(recording.Id, 3, RecordingScenario.WebmStart.Length + 3);

        // Assert
        finish.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var read = await FactoryClient.GetRecordingAsync(recording.Id);
        read.Status.ShouldBe(nameof(RecordingStatus.Receiving));
        read.StoredSlices.ShouldBe([0, 2]);
    }

    [Test]
    public async Task a_second_finish_gives_the_same_answer()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);

        // Act
        var again = await FactoryClient.FinishAsync(recording.Id, 2, recording.ByteLength);

        // Assert
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    [Property("Rule", "REC-7")]
    public async Task a_second_finish_and_a_retry_queue_the_work_again_while_it_waits()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);
        var before = await RecordingSweepTests.CountJobsAsync("transcribe-recording", recording.Id);

        // Act
        var finish = await FactoryClient.FinishAsync(recording.Id, 2, recording.ByteLength);
        var retry = await FactoryClient.PostAsync(ApiRoutes.Recordings.Retry(recording.Id), null);

        // Assert
        finish.StatusCode.ShouldBe(HttpStatusCode.OK);
        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordingSweepTests.CountJobsAsync("transcribe-recording", recording.Id)).ShouldBeGreaterThanOrEqualTo(before + 2);
    }

    [Test]
    public async Task a_first_slice_that_is_not_the_named_format_is_refused()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);

        // Act
        var response = await FactoryClient.PutSliceAsync(recording.Id, 0, "MZ this is a program"u8.ToArray());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await FactoryClient.GetRecordingAsync(recording.Id)).StoredSlices.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "REC-4")]
    public async Task a_slice_over_the_limit_is_refused_with_a_problem()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);

        // Act
        var response = await FactoryClient.PutSliceAsync(recording.Id, 1, RecordingScenario.Bytes(Recording.MaxSliceBytes + 1));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await FactoryClient.GetRecordingAsync(recording.Id)).StoredSlices.ShouldBeEmpty();
    }

    [Test]
    public async Task a_slice_at_the_limit_is_stored()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);

        // Act
        var response = await FactoryClient.PutSliceAsync(recording.Id, 1, RecordingScenario.Bytes(Recording.MaxSliceBytes));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task a_slice_of_another_media_type_is_refused()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);

        // Act
        var response = await FactoryClient.PutSliceAsync(recording.Id, 0, RecordingScenario.WebmStart, "application/json");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
    }

    [Test]
    public async Task an_empty_slice_is_refused()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);

        // Act
        var response = await FactoryClient.PutSliceAsync(recording.Id, 1, []);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Test]
    public async Task the_owner_downloads_the_audio_with_its_type_and_a_range()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);
        using var request = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Recordings.File(recording.Id, "audio.webm"));
        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 3);

        // Act
        var response = await FactoryClient.SendAsync(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PartialContent);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("audio/webm");
        response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        response.Headers.GetValues("X-Content-Type-Options").ShouldHaveSingleItem().ShouldBe("nosniff");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await response.Content.ReadAsByteArrayAsync()).ShouldBe(RecordingScenario.WebmStart[..4]);
    }

    [Test]
    public async Task a_download_with_no_session_is_401()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);
        using var anonymous = TestingWebApplicationFactory.Instance.CreateClient();

        // Act
        var response = await anonymous.GetAsync(ApiRoutes.Recordings.File(recording.Id, "audio.webm"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    [Property("Rule", "REC-10")]
    public async Task a_download_of_the_file_of_another_user_is_404()
    {
        // Arrange
        var (sessionId, _, member) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);
        FactoryClient.SignInAsAppUser(member.Identifier);

        // Act
        var file = await FactoryClient.GetAsync(ApiRoutes.Recordings.File(recording.Id, "audio.webm"));
        var row = await FactoryClient.GetAsync(ApiRoutes.Recordings.GetRecord(recording.Id));
        var slice = await FactoryClient.PutSliceAsync(recording.Id, 2, RecordingScenario.Bytes(1));

        // Assert
        file.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        row.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        slice.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    [Arguments("..%2Faudio.webm")]
    [Arguments("..%2F..%2F..%2Fappsettings.json")]
    [Arguments("work.wav")]
    [Arguments("audio.mp4")]
    public async Task a_name_other_than_the_audio_file_is_refused(string name)
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);

        // Act
        var response = await FactoryClient.GetAsync($"{ApiRoutes.Recordings.GetRecord(recording.Id)}/files/{name}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task a_download_while_the_upload_runs_is_404()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddRecordingAsync(sessionId);

        // Act
        var response = await FactoryClient.GetAsync(ApiRoutes.Recordings.File(recording.Id, "audio.webm"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    [Property("Rule", "REC-24")]
    public async Task the_delete_of_a_session_takes_its_recordings_and_their_files()
    {
        // Arrange
        var (sessionId, admin, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);
        var row = RecordingScenario.RowOf(recording.Id, admin);
        // The file of a slice whose save lost to the finish, which no step joins.
        var leftover = RecordingFiles.Slice(row, 2, "0011");
        using (var content = new MemoryStream([1]))
            await Store.WriteAsync(leftover, content, CancellationToken.None);

        // Act
        var delete = await FactoryClient.DeleteAsync(ApiRoutes.Sessions.GetRecord(sessionId));

        // Assert
        delete.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FactoryClient.GetAsync(ApiRoutes.Recordings.GetRecord(recording.Id))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        Store.FolderNamesUnder(RecordingFiles.OwnerFolder(admin.TenantId, admin.Id)).ShouldNotContain(recording.Id);
        Store.Exists(RecordingFiles.Audio(row)).ShouldBeFalse();
        Store.Exists(leftover).ShouldBeFalse();
    }

    [Test]
    public async Task the_delete_of_a_recording_takes_its_folder_and_leaves_the_session()
    {
        // Arrange
        var (sessionId, admin, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);

        // Act
        var delete = await FactoryClient.DeleteAsync(ApiRoutes.Recordings.GetRecord(recording.Id));

        // Assert
        delete.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Store.FolderNamesUnder(RecordingFiles.OwnerFolder(admin.TenantId, admin.Id)).ShouldNotContain(recording.Id);
        (await FactoryClient.GetAsync(ApiRoutes.Sessions.GetRecord(sessionId))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task the_recordings_of_a_session_are_listed_for_its_owner()
    {
        // Arrange
        var (sessionId, _, _) = await SignedInWithSessionAsync();
        var recording = await FactoryClient.AddFinishedRecordingAsync(sessionId);

        // Act
        var list = await FactoryClient.GetFromJsonAsync<RecordingDto[]>(ApiRoutes.Recordings.OfSession(sessionId));

        // Assert
        list!.ShouldHaveSingleItem().Id.ShouldBe(recording.Id);
    }

    [Test]
    public async Task a_recording_needs_a_session_of_the_caller()
    {
        // Arrange
        var (sessionId, _, member) = await SignedInWithSessionAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);

        // Act
        var response = await FactoryClient.PostAsJsonAsync(ApiRoutes.Recordings.OfSession(sessionId), new { clientRecordingId = "x", format = "Webm" });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    [Property("Rule", "REC-14")]
    public async Task the_status_says_that_the_jobs_run_and_names_no_fault()
    {
        // Arrange
        await SignedInWithSessionAsync();

        // Act
        var status = await FactoryClient.GetFromJsonAsync<JsonElement>(ApiRoutes.Recordings.Status);

        // Assert
        status.GetProperty("jobsStopped").GetBoolean().ShouldBeFalse();
        status.GetProperty("jobsStoppedText").ValueKind.ShouldBe(JsonValueKind.Null);
        GetTranscriptionStatus.JobsStoppedText.ShouldNotContain("Exception");
    }
}
