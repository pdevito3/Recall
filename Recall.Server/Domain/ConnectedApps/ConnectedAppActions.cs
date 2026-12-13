namespace Recall.Server.Domain.ConnectedApps;

using AuditEntries;

// An app is install-wide, so each action is recorded on the tenant of the Admin who made it, as for a login provider.

[AuditActionName("connected_app_added")]
public sealed record ConnectedAppAdded(
    AuditSubject Subject,
    [property: NotSensitive] string ClientId,
    [property: NotSensitive] string Name,
    [property: NotSensitive] string RedirectUris) : AuditAction(Subject);

[AuditActionName("connected_app_updated")]
public sealed record ConnectedAppUpdated(
    AuditSubject Subject,
    [property: NotSensitive] string ClientId,
    [property: NotSensitive] string Name,
    [property: NotSensitive] string RedirectUris) : AuditAction(Subject);

[AuditActionName("connected_app_deleted")]
public sealed record ConnectedAppDeleted(
    AuditSubject Subject,
    [property: NotSensitive] string ClientId,
    [property: NotSensitive] string Name,
    int EndedSignIns) : AuditAction(Subject);
