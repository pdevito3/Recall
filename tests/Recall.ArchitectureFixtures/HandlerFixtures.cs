// Each type in this file is a fixture for the handler rules of EntrypointBoundaryTests. A type named "Clean..." breaks
// no rule. Each other type breaks one rule in one way. Do not fix the violations.

namespace Recall.ArchitectureFixtures.Core.Handlers;

using Recall.Server.Databases;
using Recall.Server.Domain.Users;
using MediatR;
using Microsoft.EntityFrameworkCore;

public static class CleanCheckThenLoad
{
    public sealed record Query(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard) : IRequestHandler<Query, int>
    {
        public async Task<int> Handle(Query request, CancellationToken cancellationToken)
        {
            await permissionGuard.RequireAsync(Permission.ReadUsers(), cancellationToken);
            return await dbContext.Users.CountAsync(u => u.Id == request.Id, cancellationToken);
        }
    }
}

public static class CleanLoadWithNoCheck
{
    public sealed record Query(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, int>
    {
        public Task<int> Handle(Query request, CancellationToken cancellationToken)
            => dbContext.Users.CountAsync(u => u.Id == request.Id, cancellationToken);
    }
}

// Rule 8: the handler loads a DbSet, then requires the permission
public static class LoadBeforeTheCheck
{
    public sealed record Query(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard) : IRequestHandler<Query, int>
    {
        public async Task<int> Handle(Query request, CancellationToken cancellationToken)
        {
            var count = await dbContext.Users.CountAsync(u => u.Id == request.Id, cancellationToken);
            var caller = await permissionGuard.GetCallerAsync(cancellationToken);
            caller.Require(Permission.ReadUsers());
            return count;
        }
    }
}

// Rule 8: the handler loads through Set<T>(), then checks through a method that calls Require
public static class SetBeforeAGuardMethod
{
    public sealed record Query(string Id) : IRequest<int>;

    public static void Guard(Caller caller) => caller.RequireRecognized();

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard) : IRequestHandler<Query, int>
    {
        public async Task<int> Handle(Query request, CancellationToken cancellationToken)
        {
            var count = await dbContext.Set<User>().CountAsync(u => u.Id == request.Id, cancellationToken);
            Guard(await permissionGuard.GetCallerAsync(cancellationToken));
            return count;
        }
    }
}

// Rule 8: the handler loads a DbSet, then requires the journal owner
public static class LoadBeforeTheJournalCheck
{
    public sealed record Query(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, int>
    {
        public async Task<int> Handle(Query request, CancellationToken cancellationToken)
        {
            var count = await dbContext.Users.CountAsync(u => u.Id == request.Id, cancellationToken);
            dbContext.RequireJournalOwner();
            return count;
        }
    }
}

// StaleVersionCatchTests: a catch of StaleVersionException in an async method that a handler calls
public static class CatchOfAStaleVersion
{
    public static async Task<int> Save(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        try
        {
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Recall.Server.Exceptions.StaleVersionException)
        {
            return 0;
        }
    }
}

// StaleVersionCatchTests: a filter that picks StaleVersionException, in a method that a lambda of a handler calls
public static class FilterOfAStaleVersion
{
    public static int Save(AppDbContext dbContext)
    {
        try
        {
            return dbContext.SaveChanges();
        }
        catch (Exception exception) when (exception is Recall.Server.Exceptions.StaleVersionException)
        {
            return 0;
        }
    }
}

// StaleVersionCatchTests: no request runs this catch, so RaceRetryBehavior could not run its work again
public static class CatchOfAStaleVersionOutsideARequest
{
    public static async Task<int> Save(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        try
        {
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Recall.Server.Exceptions.StaleVersionException)
        {
            return 0;
        }
    }
}

// StaleVersionCatchTests: a handler that reaches CatchOfAStaleVersion and FilterOfAStaleVersion
public static class CleanCallsOfAStaleVersionCatch
{
    public sealed record Command : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            Func<int> filtered = () => FilterOfAStaleVersion.Save(dbContext);
            return await CatchOfAStaleVersion.Save(dbContext, cancellationToken) + filtered();
        }
    }
}

// Rule 11: a command that runs again when raced, and saves two times
public static class SaveTwice
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var first = await dbContext.SaveChangesAsync(cancellationToken);
            return first + await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}

// Rule 11: a command that runs again saves in a loop
public static class SaveInALoop
{
    public sealed record Command(int Count) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var saved = 0;
            for (var run = 0; run < request.Count; run++)
                saved += await dbContext.SaveChangesAsync(cancellationToken);
            return saved;
        }
    }
}

// Rule 11: a command that runs again saves, then calls a method of its handler that saves
public static class SaveThenAHelperThatSaves
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var first = await dbContext.SaveChangesAsync(cancellationToken);
            return first + await SaveAgainAsync(cancellationToken);
        }

        private Task<int> SaveAgainAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
    }
}

// Rule 11: a command that runs again commits a first save inside a catch of each exception, then saves again
public static class FirstSaveTakesEachException
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return 0;
            }

            return await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}

// Rule 11: the second save is inside a catch of one exception type, so a stale version leaves it and runs the command again
public static class SecondSaveInANarrowFilter
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var first = await dbContext.SaveChangesAsync(cancellationToken);
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException exception) when (exception.InnerException is not null)
            {
                return first;
            }

            return first;
        }
    }
}

// Rule 11: the second save is inside a catch of each exception that throws it again
public static class SecondSaveInACatchThatThrowsAgain
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var first = await dbContext.SaveChangesAsync(cancellationToken);
            try
            {
                return first + await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception)
            {
                first = 0;
                throw;
            }
        }
    }
}

// Rule 11: the second save is inside a filter on each exception whose condition lets a stale version out
public static class SecondSaveInAConditionOnEachException
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var first = await dbContext.SaveChangesAsync(cancellationToken);
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                return 0;
            }

            return first;
        }
    }
}

// Not rule 11: a command that runs again saves one time on each of two paths
public static class SaveOnEachPath
{
    public sealed record Command(bool Early) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            if (request.Early)
                return await SaveEarlyAsync(cancellationToken);

            return await dbContext.SaveChangesAsync(cancellationToken);
        }

        private Task<int> SaveEarlyAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
    }
}

// Not rule 11: the second save is inside a try whose catch takes each exception, so it cannot run the command again
public static class SecondSaveTakesEachException
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var first = await dbContext.SaveChangesAsync(cancellationToken);
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return first;
            }

            return first;
        }
    }
}

// Not rule 11: a command that runs again saves one time, in the work of the lock
public static class CleanSaveOnceInTheLock
{
    public sealed record Command(string TenantId) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public Task<int> Handle(Command request, CancellationToken cancellationToken)
            => RootLock.Tenant.RunExclusiveAsync(dbContext, request.TenantId, ct => dbContext.SaveChangesAsync(ct), cancellationToken);
    }
}

// Rule 12: a handler that takes the lock two times
public static class TwoLocks
{
    public sealed record Command(string TenantId) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var first = await RootLock.Tenant.RunSharedAsync(dbContext, request.TenantId, _ => Task.FromResult(1), cancellationToken);
            return first + await RootLock.Tenant.RunSharedAsync(dbContext, request.TenantId, _ => Task.FromResult(1), cancellationToken);
        }
    }
}

// Rule 13: core creates a command whose handler takes a lock
public static class CoreWithLockingCommand
{
    public static object Create() => new TwoLocks.Command("ten_fixture");
}

// Rule 14: a command that runs again logs, and then saves
public static class LogBeforeTheSave
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, Serilog.ILogger logger) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            logger.Information("Saving {Id}", request.Id);
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}

// Not rule 14: a command that runs again logs on a path with no save, and after the save
public static class CleanLogAfterTheSave
{
    public sealed record Command(string Id) : IRequest<int>, Recall.Server.Resources.IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, Serilog.ILogger logger) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            if (request.Id.Length == 0)
            {
                logger.Warning("No ID");
                return 0;
            }

            var saved = await dbContext.SaveChangesAsync(cancellationToken);
            logger.Information("Saved {Id}", request.Id);
            return saved;
        }
    }
}

// Rule 15: a SavingChanges hook of an interceptor that writes
public sealed class WriteInSavingChanges : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
{
    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
        Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is AppDbContext dbContext)
            await DeleteOldAsync(dbContext, cancellationToken);
        return result;
    }

    private static Task<int> DeleteOldAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        => dbContext.Users.Where(u => u.Id == "old").ExecuteDeleteAsync(cancellationToken);
}

// Rule 15: a handler of the SavedChanges event of a context that saves
public sealed class SaveInSavedChanges
{
    public static void Subscribe(AppDbContext dbContext) => dbContext.SavedChanges += OnSaved;

    private static void OnSaved(object? sender, Microsoft.EntityFrameworkCore.SavedChangesEventArgs e)
        => (sender as DbContext)?.SaveChanges();
}

// Not rule 15: a SavingChanges hook that only reads
public sealed class CleanReadInSavingChanges : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
{
    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
        Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is AppDbContext dbContext)
            await dbContext.Users.CountAsync(cancellationToken);
        return result;
    }
}
