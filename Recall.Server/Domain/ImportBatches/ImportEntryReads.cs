namespace Recall.Server.Domain.ImportBatches;

using System.Diagnostics;
using Databases;
using Microsoft.EntityFrameworkCore;

/// <summary>The read of the entries of a batch, from a date to a date, that both the review in Recall and an agent use.</summary>
public static class ImportEntryReads
{
    public static async Task<(ImportBatch Batch, List<ImportEntry> Entries, List<DateOnly> RejectedDays)> ReadAsync(
        AppDbContext dbContext, string id, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        Activity.Current?.SetTag("app.import_batch_id", id);

        var batch = await dbContext.ImportBatches
            .TagWithOperationCallSite("import_batches.entries.batch")
            .AsNoTracking()
            .Include(b => b.Days)
            .GetBatchAsync(id, cancellationToken);
        var query = dbContext.ImportEntries
            .TagWithOperationCallSite("import_batches.entries.list")
            .AsNoTracking()
            .Where(e => e.BatchId == batch.Id);
        if (from is { } first)
            query = query.Where(e => e.Agent.Date >= first);
        if (to is { } last)
            query = query.Where(e => e.Agent.Date <= last);
        var entries = await query
            .OrderBy(e => e.Agent.Date).ThenBy(e => e.Agent.Position)
            .ToListAsync(cancellationToken);
        var rejectedDays = batch.Days
            .Where(d => d.Rejected && (from is null || d.Date >= from) && (to is null || d.Date <= to))
            .Select(d => d.Date)
            .Order()
            .ToList();
        return (batch, entries, rejectedDays);
    }
}
