// Each type in this file is a fixture for JournalWriterEffectTests. A type named "Clean..." breaks no rule. Each other
// type has an effect outside its save and no RequireJournalWriter before it. Do not fix the violations.

namespace Recall.ArchitectureFixtures.Core.JournalWriterEffects;

using MediatR;
using Recall.Server.Databases;
using Recall.Server.Domain.Users;
using Recall.Server.Resources.Storage;

public static class DeletesAFileBeforeTheGuard
{
    public sealed record Command(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            fileStore.Delete(FileKey.ForTenant(request.Id));
            dbContext.RequireJournalWriter();
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}

public static class WritesAFileInAHelper
{
    public sealed record Command(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            await Files.WriteAsync(fileStore, request.Id, cancellationToken);
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}

public static class Files
{
    public static Task WriteAsync(FileStore fileStore, string id, CancellationToken cancellationToken)
        => fileStore.WriteAsync(FileKey.ForTenant(id), (_, _) => Task.CompletedTask, cancellationToken);
}

public static class CleanGuardThenWrite
{
    public sealed record Command(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalWriter();
            await Files.WriteAsync(fileStore, request.Id, cancellationToken);
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}

public static class DeletesAFileAfterTheSave
{
    public sealed record Command(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            var saved = await dbContext.SaveChangesAsync(cancellationToken);
            fileStore.Delete(FileKey.ForTenant(request.Id));
            return saved;
        }
    }
}

public static class CleanManagerDeletesAFileAfterTheSave
{
    public sealed record Command(string Id) : IRequest<int>;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard, FileStore fileStore) : IRequestHandler<Command, int>
    {
        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            await permissionGuard.RequireAsync(Permission.ManageTenant(), cancellationToken);
            var saved = await dbContext.SaveChangesAsync(cancellationToken);
            fileStore.Delete(FileKey.ForTenant(request.Id));
            return saved;
        }
    }
}
