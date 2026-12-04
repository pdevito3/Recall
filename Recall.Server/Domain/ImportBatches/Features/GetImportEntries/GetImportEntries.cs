namespace Recall.Server.Domain.ImportBatches.Features;

using Databases;
using Dtos;
using Mappings;
using MediatR;

public static class GetImportEntries
{
    /// <summary>The read of the review in Recall. Each entry has its document (IMP-32).</summary>
    public sealed record Query(string Id, DateOnly? From, DateOnly? To) : IRequest<ImportEntryPageDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, ImportEntryPageDto>
    {
        public async Task<ImportEntryPageDto> Handle(Query request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalOwner();
            var (batch, entries, rejectedDays) = await ImportEntryReads.ReadAsync(dbContext, request.Id, request.From, request.To, cancellationToken);
            return new ImportEntryPageDto
            {
                Version = batch.Version,
                Entries = entries.Select(e => e.ToImportEntryDto(batch)).ToList(),
                RejectedDays = rejectedDays,
            };
        }
    }
}
