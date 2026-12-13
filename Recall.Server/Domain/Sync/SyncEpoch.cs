namespace Recall.Server.Domain.Sync;

using System.Security.Cryptography;
using Databases;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// One start of the server. A restore copies an older data file back, so the feed sequences after the backup come again with
/// other rows, and the versions move back. The rows of the starts after the backup are gone, so a cursor that names the token of
/// such a start gets 422 (SES-17).
/// </summary>
[NotAudited("Only the start of the server writes it. A row holds a random token and no business data.")]
public class SyncEpoch
{
    public const int TokenLength = 16;

    public long Number { get; private set; }

    public string Token { get; private set; } = default!;

    /// <summary>Runs once at each start, after the migrations and before Kestrel binds, so each cursor of this start names it.</summary>
    public static async Task BeginAsync(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        await dbContext.SyncEpochs.AddAsync(new SyncEpoch { Token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TokenLength / 2)) },
            cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The token of this start, or null on a database that no start of the server prepared.</summary>
    public static Task<string?> CurrentAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        => dbContext.SyncEpochs
            .TagWithOperationCallSite("sync.epoch")
            .OrderByDescending(e => e.Number)
            .Select(e => e.Token)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>True when a restore dropped the start of the token. A null token is from a client of an older release.</summary>
    public static async Task<bool> IsGoneAsync(AppDbContext dbContext, string? token, CancellationToken cancellationToken)
        => token is not null && !await dbContext.SyncEpochs
            .TagWithOperationCallSite("sync.epoch_known")
            .AnyAsync(e => e.Token == token, cancellationToken);

    private SyncEpoch()
    {
    }
}
