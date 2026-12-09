namespace Recall.Server.Domain.Sessions.Features;

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cleanup;
using Databases;
using Dtos;
using Exceptions;
using LifeDetails;
using Mappings;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;

public static partial class RecordCleanupResult
{
    public sealed record Command(string Id, CleanupResultDto Dto) : IRequest<SessionDto>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, CleanupCompletion completion, TimeProvider timeProvider) : IRequestHandler<Command, SessionDto>
    {
        private const string BaseField = "baseRawRevision";
        private const string CleanedBaseField = "baseCleanedRevision";
        private const string CleanedField = "cleanedMarkdown";
        private const string UnusableText = "The result of this Cleanup is empty, too long, or has a character that is not allowed.";

        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<SessionDto> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.session_id", request.Id);

            var session = await dbContext.Sessions
                .TagWithOperationCallSite("sessions.record_cleanup_result.load")
                .GetById(request.Id, cancellationToken);

            var dto = request.Dto;
            ValidationException.Must(dto.BaseRawRevision >= DraftSlot.FirstRevision && dto.BaseRawRevision <= session.Raw.LatestRevision, BaseField, "The base Raw Revision is not a Revision of this Session.");
            ValidationException.Must(dto.BaseCleanedRevision >= DraftSlot.NoRevision && dto.BaseCleanedRevision <= session.Cleaned.LatestRevision, CleanedBaseField, "The base Cleaned Revision is not a Revision of this Session.");

            var output = CleanupOutput.Checked(dto.CleanedMarkdown, dto.Synopsis, dto.TopicSuggestions, dto.PeopleProposal, dto.MoodSuggestions, new LifeDetailReading.NotRead());
            ValidationException.Must(output is not null, CleanedField, UnusableText);

            // A repeat of a result gets the stored Session and writes nothing. A later hand edit, tag, or Cleanup stays, and the
            // device reads them in this answer, because a copy of the first answer would take them back on the device.
            var hash = DeviceResultHashOf(output!, dto.BaseRawRevision, dto.BaseCleanedRevision);
            var isRepeat = await dbContext.CleanedRevisions
                .TagWithOperationCallSite("sessions.record_cleanup_result.repeat")
                .AnyAsync(revision => revision.SessionId == session.Id && revision.DeviceResultHash == hash, cancellationToken);
            if (!isRepeat)
            {
                var outcome = await completion.OutcomeOfAsync(session, output!, cancellationToken);
                ValidationException.Must(outcome is not null, CleanedField, UnusableText);

                session.TakeDeviceCleanup(outcome!, dto.BaseRawRevision, dto.BaseCleanedRevision, timeProvider.GetUtcNow(), hash);
                await dbContext.SaveChangesAsync(cancellationToken);
                _logger.Here().Information("Took a Cleanup result from a device for session {SessionId}", session.Id);
            }

            return session.ToSessionDto(await ProposalPeople.LoadAsync(dbContext, [session], cancellationToken));
        }
    }

    /// <summary>
    /// The stored hash of each earlier result has these fields in this order, so a field that a later output adds stays out.
    /// A device that sends a result again after a deploy then finds it.
    /// </summary>
    internal static string DeviceResultHashOf(CleanupOutput output, int baseRawRevision, int baseCleanedRevision)
    {
        var hashed = new HashedResult(
            baseRawRevision,
            baseCleanedRevision,
            new HashedOutput(output.CleanedMarkdown, output.Synopsis, output.TopicSuggestions, output.PersonNames, output.MoodSuggestions));
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(hashed, HashJson.Default.HashedResult)));
    }

    private sealed record HashedResult(
        [property: JsonPropertyName("baseRawRevision")] int BaseRawRevision,
        [property: JsonPropertyName("baseCleanedRevision")] int BaseCleanedRevision,
        [property: JsonPropertyName("output")] HashedOutput Output);

    private sealed record HashedOutput(
        string CleanedMarkdown, string Synopsis, IReadOnlyList<string> TopicSuggestions, IReadOnlyList<string> PersonNames, IReadOnlyList<string> MoodSuggestions);

    [JsonSerializable(typeof(HashedResult))]
    private sealed partial class HashJson : JsonSerializerContext;
}
