namespace Recall.Server.Domain.Recordings.Features;

using Databases;
using Dtos;
using MediatR;
using Resources.Jobs;
using Transcription;

public static class GetTranscriptionStatus
{
    public const string JobsStoppedText =
        "The background work that turns audio into text stopped. Your audio and your words are safe, and no new text comes until the Owner restarts the server.";

    public sealed record Query : IRequest<TranscriptionStatusDto>;

    public sealed class Handler(AppDbContext dbContext, JobHostStatus jobHostStatus, ModelStore modelStore)
        : IRequestHandler<Query, TranscriptionStatusDto>
    {
        public Task<TranscriptionStatusDto> Handle(Query request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalOwner();
            return Task.FromResult(StatusOf(jobHostStatus.TranscriptionIsStopped ? jobHostStatus.StoppedCause() : null, modelStore.Status));
        }
    }

    public static TranscriptionStatusDto StatusOf(string? jobsStoppedCause, ModelStatus model) => new()
    {
        JobsStopped = jobsStoppedCause is not null,
        JobsStoppedText = jobsStoppedCause is null ? null : JobsStoppedText,
        Model = model.ToString(),
        ModelText = RecordingViews.ModelTextOf(model),
    };
}
