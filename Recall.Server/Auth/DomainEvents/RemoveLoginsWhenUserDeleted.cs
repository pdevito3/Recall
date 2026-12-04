namespace Recall.Server.Auth.DomainEvents;

using Databases;
using Domain;
using Domain.Users.DomainEvents;
using Entities;
using Microsoft.EntityFrameworkCore;

public sealed class RemoveLoginsWhenUserDeleted : IDomainEventHandler<UserDeleted>
{
    public async Task Handle(UserDeleted domainEvent, AppDbContext dbContext, CancellationToken cancellationToken)
    {
        var userId = domainEvent.UserId;
        dbContext.Set<ExternalLogin>().RemoveRange(await dbContext.Set<ExternalLogin>()
            .TagWithOperationCallSite("auth.user_deleted.logins")
            .Where(l => l.UserId == userId)
            .ToListAsync(cancellationToken));
        dbContext.Set<PasswordCredential>().RemoveRange(await dbContext.Set<PasswordCredential>()
            .TagWithOperationCallSite("auth.user_deleted.password")
            .Where(p => p.UserId == userId)
            .ToListAsync(cancellationToken));
        await SessionStore.RemoveSessionsOfUserInSaveAsync(dbContext, userId, cancellationToken);
        dbContext.Set<AppCode>().RemoveRange(await dbContext.Set<AppCode>()
            .TagWithOperationCallSite("auth.user_deleted.app_codes")
            .Where(c => c.UserId == userId)
            .ToListAsync(cancellationToken));
    }
}
