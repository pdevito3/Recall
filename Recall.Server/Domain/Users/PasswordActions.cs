namespace Recall.Server.Domain.Users;

using AuditEntries;

/// <summary>A person chose a password: at the setup, or after a temporary password (PWD-16). It holds no password and no hash.</summary>
[AuditActionName("password_chosen")]
public sealed record PasswordChosen(AuditSubject Subject) : AuditAction(Subject);

/// <summary>A person changed the password with the current one (PWD-17). It holds no password and no hash.</summary>
[AuditActionName("password_changed")]
public sealed record PasswordChanged(AuditSubject Subject) : AuditAction(Subject);

/// <summary>The operator set the login name and the password of this Admin through the <c>claim-owner</c> file (PWD-19). It holds no password and no hash.</summary>
[AuditActionName("owner_password_set")]
public sealed record OwnerPasswordSet(AuditSubject Subject, [property: Sensitive] string LoginName) : AuditAction(Subject);

/// <summary>A link after a temporary password deleted that temporary password (IDP-20). It holds no password and no hash.</summary>
[AuditActionName("temporary_password_ended")]
public sealed record TemporaryPasswordEnded(AuditSubject Subject) : AuditAction(Subject);
