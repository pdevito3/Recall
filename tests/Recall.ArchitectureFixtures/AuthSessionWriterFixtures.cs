// Each type in this file is a fixture for AuthSessionWriterTests. A type named "Clean..." breaks no rule. Each other
// type writes an auth session outside SessionStore in one way. Do not fix the violations.

namespace Recall.ArchitectureFixtures.Core.AuthSessionWriters;

using Recall.Server.Auth.Entities;
using Recall.Server.Databases;
using Microsoft.EntityFrameworkCore;

public static class RemovesThroughTheSet
{
    public static void Remove(AppDbContext dbContext, AuthSession session) => dbContext.Set<AuthSession>().Remove(session);
}

public static class AddsThroughTheContext
{
    public static void Add(AppDbContext dbContext, AuthSession session) => dbContext.Add(session);
}

public static class EndsWithExecuteUpdate
{
    public static Task<int> End(AppDbContext dbContext)
        => dbContext.Set<AuthSession>().ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, DateTimeOffset.UnixEpoch));
}

public static class RevokesThroughTheEntry
{
    public static void Revoke(AppDbContext dbContext, AuthSession session)
        => dbContext.Entry(session).Property(s => s.RevokedAt).CurrentValue = DateTimeOffset.UnixEpoch;
}

public static class DeletesThroughTheEntryState
{
    public static void Delete(AppDbContext dbContext, AuthSession session) => dbContext.Entry(session).State = EntityState.Deleted;
}

public static class RemovesARangeOfObjects
{
    public static void Remove(AppDbContext dbContext, AuthSession session) => dbContext.RemoveRange(session);
}

public static class CleanRemovesARangeOfOtherRows
{
    public static void Remove(AppDbContext dbContext, object row) => dbContext.RemoveRange(row);
}

public static class CleanReadsASession
{
    public static Task<int> Count(AppDbContext dbContext) => dbContext.Set<AuthSession>().CountAsync();
}
