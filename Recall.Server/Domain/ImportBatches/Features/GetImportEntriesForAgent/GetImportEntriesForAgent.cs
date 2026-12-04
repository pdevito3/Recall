namespace Recall.Server.Domain.ImportBatches.Features;

using Databases;
using Dtos;
using Mappings;
using MediatR;

public static class GetImportEntriesForAgent
{
    /// <summary>The read of an agent. The agent sent Raw, so the reply has no document and makes none.</summary>
    public sealed record Query(string Id, DateOnly? From, DateOnly? To) : IRequest<ImportEntryPageForAgentDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, ImportEntryPageForAgentDto>
    {
        public async Task<ImportEntryPageForAgentDto> Handle(Query request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalOwner();
            var (batch, entries, rejectedDays) = await ImportEntryReads.ReadAsync(dbContext, request.Id, request.From, request.To, cancellationToken);
            return new ImportEntryPageForAgentDto
            {
                Version = batch.Version,
                Entries = entries.Select(e => e.ToImportEntryForAgentDto(batch)).ToList(),
                RejectedDays = rejectedDays,
            };
        }
    }
}
