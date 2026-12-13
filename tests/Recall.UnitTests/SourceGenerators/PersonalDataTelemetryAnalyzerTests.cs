namespace Recall.UnitTests.SourceGenerators;

using System.Collections.Immutable;
using System.Globalization;
using Recall.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Shouldly;

public class PersonalDataTelemetryAnalyzerTests
{
    [Test]
    public async Task a_dto_text_in_a_tag_of_the_past_mistake_gets_fsttel006()
    {
        // Act
        var diagnostics = await RunInMethod("""Activity.Current?.SetTag("app.user_email", dto.Email);""");

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("FSTTEL006");
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            "The tag value 'dto.Email' reads AddThingDto.Email, which is text that the caller sent or that the API shows. "
            + "Telemetry carries ids, names of operations, counts, and values from a fixed set. Tag or log the id of the entity, "
            + "or the value object of a fixed set, such as UserRole, after the handler parses the text. See the privacy rule in docs/telemetry.md.");
    }

    [Test]
    public async Task a_sensitive_member_in_a_log_property_gets_fsttel006()
    {
        // Act
        var diagnostics = await RunInMethod("""_logger.Here().Information("Added life detail {Text}", detail.Text);""");

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            "The log property 'detail.Text' reads LifeDetail.Text, which is marked [Sensitive]. "
            + "Telemetry carries ids, names of operations, counts, and values from a fixed set. "
            + """Log the id of the entity in its place, for example _logger.Here().Information("Updated user {UserId}", user.Id). """
            + "See the privacy rule in docs/telemetry.md.");
    }

    [Test]
    [Arguments("""Activity.Current?.SetTag("app.user.email", user.Email);""", "user.Email")]
    [Arguments("""Activity.Current?.SetTag("app.user.email", user.Email.Value);""", "user.Email.Value")]
    [Arguments("""Activity.Current?.SetTag("app.user.name", user.FirstName.ToUpperInvariant());""", "user.FirstName.ToUpperInvariant()")]
    [Arguments("""Activity.Current?.SetTag("app.user.name", $"{user.FirstName} {user.LastName}");""", """
        $"{user.FirstName} {user.LastName}"
        """)]
    [Arguments("""Activity.Current?.AddTag("app.user.name", user.Username);""", "user.Username")]
    [Arguments("""Activity.Current?.SetTag("app.user.identifier", user?.Identifier);""", "user?.Identifier")]
    [Arguments("""Activity.Current?.SetTag("app.raw_revision.text", revision.Text);""", "revision.Text")]
    [Arguments("""Activity.Current?.SetTag("app.raw_revision.saved_at", revision.SavedAt);""", "revision.SavedAt")]
    [Arguments("""Activity.Current?.SetTag("app.session.raw", session.Raw);""", "session.Raw")]
    [Arguments("""Activity.Current?.SetTag("app.session.raw_text", session.Raw.Text);""", "session.Raw.Text")]
    [Arguments("""Activity.Current?.SetTag("app.session.raw_saved_at", session.Raw.SavedAt);""", "session.Raw.SavedAt")]
    [Arguments("""Activity.Current?.SetTag("app.thing", dto);""", "dto")]
    [Arguments("""Activity.Current?.SetTag("app.user", user);""", "user")]
    [Arguments("""Activity.Current?.SetBaggage("app.user.email", user.Email.Value);""", "user.Email.Value")]
    [Arguments("""System.Diagnostics.Metrics.Counter<int> counter = null!; counter.Add(1, new KeyValuePair<string, object?>("app.user.name", user.FirstName));""", "user.FirstName")]
    [Arguments("""using var activity = Telemetry.Trace([("app.user.name", user.FirstName)], "users.update");""", "user.FirstName")]
    [Arguments("""Telemetry.AddEvent([("app.thing.name", dto.Name)], "things.added");""", "dto.Name")]
    [Arguments("""Activity.Current?.SetTag("app.users", string.Join(",", users.Select(u => u.Email.Value)));""", """
        string.Join(",", users.Select(u => u.Email.Value))
        """)]
    [Arguments("""var tags = new TagList(); tags.Add("app.thing.role", dto.Role);""", "dto.Role")]
    [Arguments("""var tags = new TagList { new KeyValuePair<string, object?>("app.thing.name", dto.Name) };""", "dto.Name")]
    public async Task a_tag_value_with_personal_data_gets_fsttel006(string statement, string value)
    {
        // Act
        var diagnostics = await RunInMethod(statement);

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldStartWith($"The tag value '{value}' reads ");
    }

    [Test]
    [Arguments("""_logger.Here().Information("Renamed {Name}", user.FirstName);""", "user.FirstName")]
    [Arguments("""_logger.Here().Error(exception, "Could not invite {Email}", dto.Email);""", "dto.Email")]
    [Arguments("""_logger.Here().Information("Read {A} {B} {C} {Name}", 1, 2, 3, user.LastName);""", "user.LastName")]
    [Arguments("""_logger.Here().Write(Serilog.Events.LogEventLevel.Warning, "Skipped {Name}", dto.Name);""", "dto.Name")]
    [Arguments("""_ = _logger.ForContext("Email", user.Email);""", "user.Email")]
    [Arguments("""Log.Information("Renamed {Name}", user.FirstName);""", "user.FirstName")]
    [Arguments("""_logger.Here().Information("Added {@Thing}", dto);""", "dto")]
    [Arguments("""_logger.Here().Information("Updated {@User}", user);""", "user")]
    [Arguments("""_logger.Here().Information("Added {@Session}", session);""", "session")]
    [Arguments("""_logger.Here().Information("Read {@Users}", users);""", "users")]
    [Arguments("""using var pushed = Serilog.Context.LogContext.PushProperty("Email", user.Email.Value);""", "user.Email.Value")]
    public async Task a_log_property_with_personal_data_gets_fsttel006(string statement, string value)
    {
        // Act
        var diagnostics = await RunInMethod(statement);

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldStartWith($"The log property '{value}' reads ");
    }

    [Test]
    [Arguments("""Activity.Current?.SetTag("recall.text", chunk.Text);""", "tag value 'chunk.Text' reads TranscriptChunk.Text")]
    [Arguments("""Activity.Current?.SetTag("recall.chunk", chunk);""", "tag value 'chunk' reads TranscriptChunk")]
    [Arguments("""Activity.Current?.SetTag("recall.text", heard.Text);""", "tag value 'heard.Text' reads HeardAudio.Text")]
    [Arguments("""Activity.Current?.SetTag("recall.text", saveChunk.Words);""", "tag value 'saveChunk.Words' reads Command.Words")]
    [Arguments("""Activity.Current?.SetTag("recall.text", slot.Text);""", "tag value 'slot.Text' reads DraftSlot.Text")]
    [Arguments("""Activity.Current?.SetTag("recall.text", save.Text);""", "tag value 'save.Text' reads DraftSave.Text")]
    [Arguments("""Activity.Current?.SetTag("recall.text", cleanup.CleanedMarkdown);""", "tag value 'cleanup.CleanedMarkdown' reads CleanupOutput.CleanedMarkdown")]
    [Arguments("""Activity.Current?.SetTag("recall.text", cleanup.Synopsis);""", "tag value 'cleanup.Synopsis' reads CleanupOutput.Synopsis")]
    [Arguments("""Activity.Current?.SetTag("recall.text", string.Join(",", cleanup.PersonNames));""", """tag value 'string.Join(",", cleanup.PersonNames)' reads CleanupOutput.PersonNames""")]
    [Arguments("""Activity.Current?.SetTag("recall.text", string.Join(",", cleanup.TopicSuggestions));""", """tag value 'string.Join(",", cleanup.TopicSuggestions)' reads CleanupOutput.TopicSuggestions""")]
    [Arguments("""Activity.Current?.SetTag("recall.text", source.Text);""", "tag value 'source.Text' reads SummarySourceText.Text")]
    [Arguments("""Activity.Current?.SetTag("recall.text", summaryRun.Content);""", "tag value 'summaryRun.Content' reads Command.Content")]
    [Arguments("""Activity.Current?.SetTag("recall.text", lifeText.Value);""", "tag value 'lifeText.Value' reads LifeDetailText.Value")]
    [Arguments("""Activity.Current?.SetTag("recall.text", prompt.Text);""", "tag value 'prompt.Text' reads Prompt.Text")]
    [Arguments("""Activity.Current?.SetTag("recall.text", knownWord.Term);""", "tag value 'knownWord.Term' reads KnownWord.Term")]
    [Arguments("""Activity.Current?.SetTag("recall.text", agent.Raw);""", "tag value 'agent.Raw' reads ImportAgentLayer.Raw")]
    [Arguments("""Activity.Current?.SetTag("recall.text", string.Join(",", agent.Topics));""", """tag value 'string.Join(",", agent.Topics)' reads ImportAgentLayer.Topics""")]
    [Arguments("""Activity.Current?.SetTag("recall.text", review.Words);""", "tag value 'review.Words' reads ImportReview.Words")]
    [Arguments("""Activity.Current?.SetTag("recall.text", entry.RawAtAccept());""", "tag value 'entry.RawAtAccept()' reads ImportEntry.RawAtAccept")]
    [Arguments("""Activity.Current?.SetTag("recall.text", mention.Text);""", "tag value 'mention.Text' reads MentionSpan.Text")]
    [Arguments("""Activity.Current?.SetTag("recall.text", mention.Label);""", "tag value 'mention.Label' reads MentionSpan.Label")]
    [Arguments("""Activity.Current?.SetTag("recall.text", proposal.Label);""", "tag value 'proposal.Label' reads PersonProposal.Label")]
    [Arguments("""_logger.Here().Information("Heard {Text}", chunk.Text);""", "log property 'chunk.Text' reads TranscriptChunk.Text")]
    [Arguments("""_logger.Here().Information("Heard {@Chunk}", chunk);""", "log property 'chunk' reads TranscriptChunk")]
    [Arguments("""_logger.Here().Information("Saved {Text}", slot.Text);""", "log property 'slot.Text' reads DraftSlot.Text")]
    [Arguments("""_logger.Here().Information("Cleaned {Text}", cleanup.CleanedMarkdown);""", "log property 'cleanup.CleanedMarkdown' reads CleanupOutput.CleanedMarkdown")]
    [Arguments("""_logger.Here().Information("Summed {Text}", source.Text);""", "log property 'source.Text' reads SummarySourceText.Text")]
    [Arguments("""_logger.Here().Information("Added {Text}", lifeText.Value);""", "log property 'lifeText.Value' reads LifeDetailText.Value")]
    public async Task a_carrier_of_journal_text_gets_fsttel006(string statement, string message)
    {
        // Act
        var diagnostics = await RunInMethod(statement);

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldStartWith($"The {message}, which ");
    }

    [Test]
    [Arguments("""var text = session.Raw.Text; Activity.Current?.SetTag("recall.text", text);""", "tag value 'text' reads DraftSlot.Text")]
    [Arguments("""var text = chunk.Text; _logger.Here().Information("Heard {Text}", text);""", "log property 'text' reads TranscriptChunk.Text")]
    [Arguments("""var text = string.Empty; text = cleanup.Synopsis; Activity.Current?.SetTag("recall.text", text);""", "tag value 'text' reads CleanupOutput.Synopsis")]
    [Arguments("""var text = string.Empty; text += lifeText.Value; Activity.Current?.SetTag("recall.text", text);""", "tag value 'text' reads LifeDetailText.Value")]
    [Arguments("""var words = review.Words; var trimmed = words?.Trim(); Activity.Current?.SetTag("recall.text", $"[{trimmed}]");""", "tag value '$\"[{trimmed}]\"' reads ImportReview.Words")]
    [Arguments("""var email = user.Email; Activity.Current?.SetTag("app.user.email", email!.Value);""", "tag value 'email!.Value' reads User.Email")]
    [Arguments("""var name = dto.Name; Activity.Current?.SetTag("app.thing.name", name);""", "tag value 'name' reads AddThingDto.Name")]
    public async Task a_local_that_holds_personal_data_gets_fsttel006(string statement, string message)
    {
        // Act
        var diagnostics = await RunInMethod(statement);

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldStartWith($"The {message}, which ");
    }

    [Test]
    [Arguments("""Activity.Current?.SetTag("app.user_id", user.Id);""")]
    [Arguments("""var length = chunk.Text.Length; Activity.Current?.SetTag("recall.text_length", length);""")]
    [Arguments("""var text = chunk.Text; Activity.Current?.SetTag("recall.text_length", text.Length);""")]
    [Arguments("""var text = chunk.Text; Activity.Current?.SetTag("recall.kind", text.Length == 0 ? "empty" : "words");""")]
    [Arguments("""var text = chunk.Text; var kind = "words"; Activity.Current?.SetTag("recall.kind", kind);""")]
    [Arguments("""var id = entry.Id; Activity.Current?.SetTag("app.import_entry_id", id);""")]
    [Arguments("""var name = "a"; name = name + "b"; Activity.Current?.SetTag("recall.name", name);""")]
    [Arguments("""Activity.Current?.SetTag("recall.end_sample", chunk.EndSample);""")]
    [Arguments("""Activity.Current?.SetTag("recall.mention_person_id", mention.PersonId);""")]
    [Arguments("""Activity.Current?.SetTag("recall.prompt_terms", prompt.Terms);""")]
    [Arguments("""Activity.Current?.SetTag("app.tenant_id", dto.TenantId);""")]
    [Arguments("""Activity.Current?.SetTag("app.user.role", user.Roles.First().Role.Value);""")]
    [Arguments("""Activity.Current?.SetTag("app.thing.role", UserRole.Of(dto.Role).Value);""")]
    [Arguments("""Activity.Current?.SetTag("app.user.name_length", user.FirstName.Length);""")]
    [Arguments("""Activity.Current?.SetTag("app.thing.name_length", $"{dto.Name.Length}");""")]
    [Arguments("""Activity.Current?.SetTag("app.user.has_email", user.Email is not null);""")]
    [Arguments("""Activity.Current?.SetTag("app.thing.count", dto.Count);""")]
    [Arguments("""Activity.Current?.SetTag("app.session.draft_revision", session.Raw.DraftRevision);""")]
    [Arguments("""Activity.Current?.SetTag("app.raw_revision.year", revision.SavedAt.Year);""")]
    [Arguments("""Activity.Current?.SetTag("app.life_detail.text_length", detail.Text.Length);""")]
    [Arguments("""Activity.Current?.SetTag(dto.Name, user.Id);""")]
    [Arguments("""using var activity = Telemetry.Trace([("app.user_id", user.Id)], "users.update");""")]
    [Arguments("""_logger.Here().Information("Updated user {UserId} with {Count} names", user.Id, users.Count(u => u.FirstName == dto.Name));""")]
    [Arguments("""_logger.Here().Information("Updated user {UserId}", user.Id);""")]
    [Arguments("""_logger.Here().Information("Read {A} {B} {C} {HasEmail}", 1, 2, 3, user.Email is not null);""")]
    [Arguments("""Activity.Current?.SetTag("app.user.kind", user.Email is null ? "anonymous" : "known");""")]
    [Arguments("""Activity.Current?.SetTag("app.user_id", users.First(u => u.FirstName == dto.Name).Id);""")]
    [Arguments("""_logger.Here().Information("Found {UserId}", users.Single(u => u.Email.Value == dto.Email).Id);""")]
    [Arguments("""Activity.Current?.SetTag("app.thing.status", dto.Role == "admin" ? "admin" : "member");""")]
    [Arguments("""var payload = new KeyValuePair<string, object?>("email", user.Email.Value);""")]
    [Arguments("""System.Console.WriteLine(user.FirstName + dto.Name);""")]
    [Arguments("""var pairs = new Dictionary<string, string> { [dto.Name] = user.LastName };""")]
    public async Task a_tag_or_log_property_with_ids_counts_and_fixed_values_has_no_diagnostics(string statement)
    {
        // Act
        var diagnostics = await RunInMethod(statement);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    private static Task<ImmutableArray<Diagnostic>> RunInMethod(string statement)
        => Run($$"""
            namespace App;

            using System;
            using System.Collections.Generic;
            using System.Diagnostics;
            using System.Linq;
            using Recall.Server.Domain;
            using Recall.Server.Domain.ImportBatches;
            using Recall.Server.Domain.LifeDetails;
            using Recall.Server.Domain.ModelProviders.Clients;
            using Recall.Server.Domain.Recordings.Features;
            using Recall.Server.Domain.Recordings.Transcription;
            using Recall.Server.Domain.Sessions;
            using Recall.Server.Domain.Sessions.Cleanup;
            using Recall.Server.Domain.Sessions.Content;
            using Recall.Server.Domain.Summaries;
            using Recall.Server.Domain.Summaries.Features;
            using Recall.Server.Domain.Users;
            using Recall.Server.Resources;
            using Serilog;

            public sealed record AddThingDto
            {
                public required string Name { get; init; }
                public required string Email { get; init; }
                public required string Role { get; init; }
                public required string TenantId { get; init; }
                public required int Count { get; init; }
            }

            public class Sample
            {
                private readonly ILogger _logger = Log.ForContext<Sample>();

                public void Run(AddThingDto dto, User user, List<User> users, LifeDetail detail, RawRevision revision, Session session, Exception exception,
                    TranscriptChunk chunk, HeardAudio heard, SaveTranscriptChunk.Command saveChunk, DraftSlot slot, DraftSave save,
                    CleanupOutput cleanup, SummarySourceText source, CompleteSummaryRun.Command summaryRun, LifeDetailText lifeText,
                    TranscriptionVocabulary.Prompt prompt, TranscriptionVocabulary.KnownWord knownWord, ImportAgentLayer agent,
                    ImportReview review, ImportEntry entry, MentionSpan mention, PersonProposal proposal)
                {
                    {{statement}}
                }
            }
            """);

    private static async Task<ImmutableArray<Diagnostic>> Run(string source)
    {
        var compilation = CSharpCompilation.Create(
            "Features",
            [CSharpSyntaxTree.ParseText(source, path: "Source.cs")],
            PlatformReferences.All,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

        var exceptions = new List<Exception>();
        var options = new CompilationWithAnalyzersOptions(
            new AnalyzerOptions([]),
            onAnalyzerException: (exception, _, _) => exceptions.Add(exception),
            concurrentAnalysis: true,
            logAnalyzerExecutionTime: false);
        var diagnostics = await compilation
            .WithAnalyzers([new PersonalDataTelemetryAnalyzer()], options)
            .GetAnalyzerDiagnosticsAsync(TestContext.Current!.Execution.CancellationToken);

        exceptions.ShouldBeEmpty();
        return [.. diagnostics.OrderBy(d => d.Location.SourceSpan.Start)];
    }
}
