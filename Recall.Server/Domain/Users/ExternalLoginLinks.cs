namespace Recall.Server.Domain.Users;

using System.Diagnostics;
using AuditEntries;
using Auth;
using Auth.Entities;
using Databases;
using Dtos;
using Microsoft.EntityFrameworkCore;

/// <summary>The reads and the removal of the links of a user, for the caller or for another user of the tenant.</summary>
public static class ExternalLoginLinks
{
    public static async Task<IReadOnlyList<ExternalLoginDto>> ListAsync(
        AppDbContext dbContext, LoginModes modes, Caller.Member caller, string userId, CancellationToken cancellationToken)
    {
        Activity.Current?.SetTag("app.user_id", userId);
        UserAction.ManageExternalLogins().GuardBeforeLoad(caller, userId);

        var user = await dbContext.Users
            .TagWithOperationCallSite("users.external_logins.user")
            .AsNoTracking()
            .Include(u => u.UserPermissions)
            .Include(u => u.Roles)
            .GetById(userId, cancellationToken);
        user.GuardAllows(UserAction.ManageExternalLogins(), caller);

        var links = await dbContext.Set<ExternalLogin>()
            .AsNoTracking()
            .TagWithOperationCallSite("users.external_logins.list")
            .Where(l => l.UserId == user.Id)
            .OrderBy(l => l.CreatedAt).ThenBy(l => l.Issuer).ThenBy(l => l.Subject)
            .ToListAsync(cancellationToken);
        var providers = modes.Oidc;
        return links.Select(link =>
        {
            var provider = providers.FirstOrDefault(mode => mode.HasIssuer(link.Issuer));
            return new ExternalLoginDto
            {
                Issuer = link.Issuer,
                Subject = link.Subject,
                DisplayLabel = link.DisplayLabel,
                ProviderId = provider?.Id,
                ProviderName = provider?.DisplayName,
                CreatedAt = link.CreatedAt,
                LastLoginAt = link.LastLoginAt,
            };
        }).ToList();
    }

    /// <summary>Gives the issuer of the removed link, or null when no link matched.</summary>
    public static async Task<string?> RemoveAsync(
        AppDbContext dbContext, LoginModes modes, Caller.Member caller, string userId, string issuer, string subject, CancellationToken cancellationToken)
    {
        Activity.Current?.SetTag("app.user_id", userId);
        UserAction.ManageExternalLogins().GuardBeforeLoad(caller, userId);

        // A removal can take the last way in of an Admin, so it holds the exclusive lock of the tenant (IDP-12, IDP-14).
        return await LastAdmin.RunWithTenantLockAsync(dbContext, userId, async ct =>
        {
            var user = await dbContext.Users
                .TagWithOperationCallSite("users.remove_external_login.user")
                .Include(u => u.UserPermissions)
                .Include(u => u.Roles)
                .GetById(userId, ct);
            user.GuardAllows(UserAction.ManageExternalLogins(), caller);

            // A link that is gone is the end state that the caller asked for, so a second removal also succeeds.
            if (!StorableText.CanStore(issuer) || !StorableText.CanStore(subject))
                return null;
            var link = await dbContext.Set<ExternalLogin>()
                .TagWithOperationCallSite("users.remove_external_login.link")
                .FirstOrDefaultAsync(l => l.UserId == user.Id && l.Issuer == issuer && l.Subject == subject, ct);
            if (link is null)
                return null;

            await LastAdmin.GuardLinkRemovalAsync(dbContext, modes, user, link, ct);
            dbContext.Set<ExternalLogin>().Remove(link);
            dbContext.RecordAction(new ExternalLoginRemoved(AuditSubject.Of(user), link.Issuer, link.Subject, link.DisplayLabel));
            await dbContext.SaveChangesAsync(ct);
            return link.Issuer;
        }, cancellationToken);
    }
}
