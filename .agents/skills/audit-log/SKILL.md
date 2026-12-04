---
name: audit-log
description: Keeps the audit log complete and its personal data hidden. Use when you add or change an entity, a property, a value object, or an entity configuration; when a handler must record a fact that changes no data, such as an export; when you need a set-based write, raw SQL, or an import of many rows; when RS0030, WriteGuard, AuditModelTests, or AuditSensitivityTests fails; or when you read the history of an entity.
---

# Audit log

A change keeps the log complete and its personal data hidden only when it obeys the rules in `docs/backend/audit-log.md`. Read the doc before you start.

## Procedure

1. Write an integration test that sends the command, then reads `AuditEntries` with `ReadAsync`. Assert the kind, the values, the actor, and the request name. `AuditCaptureTests` and `AuditActionTests` are the examples.
2. In the running stack, do the change, then get `/api/v1/audit-entries?entityId={root id}`. Make sure that the entry has the request name and the trace id of your request.

## Review the result

Before you call the change done, make sure that each item is true:

- [ ] Each action has an `[AuditActionName]` that no other action has. The name of a released action is the same as before.
- [ ] Each success path of a handler that records an action calls `SaveChangesAsync`.
- [ ] The integration test reads the entries of the change, and the stack shows them.
