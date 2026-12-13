namespace Recall.Server.Domain.Sync;

using Databases;
using Microsoft.EntityFrameworkCore;

public static class SyncEpochQueries
{
    /// <summary>Runs once at each start, after the migrations and before Kestrel binds, so each cursor of this start names it.</summary>
    public static async Task<SyncEpoch> BeginSyncEpochAsync(this AppDbContext dbContext, CancellationToken cancellationToken)
    {
        var epoch = SyncEpoch.Draw();
        await dbContext.SyncEpochs.AddAsync(epoch, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return epoch;
    }

    public static Task<string?> CurrentSyncEpochAsync(this AppDbContext dbContext, CancellationToken cancellationToken)
        => dbContext.SyncEpochs
            .TagWithOperationCallSite("sync.epoch")
            .OrderByDescending(e => e.Number)
            .Select(e => e.Token)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>True when a restore dropped the start of the token. A null token is from a client of an older release.</summary>
    public static async Task<bool> IsSyncEpochGoneAsync(this AppDbContext dbContext, string? token, CancellationToken cancellationToken)
        => token is not null && !await dbContext.SyncEpochs
            .TagWithOperationCallSite("sync.epoch_known")
            .AnyAsync(e => e.Token == token, cancellationToken);
}
