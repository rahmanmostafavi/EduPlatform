# Administrator permission authorization

## Purpose

Administrator authorization is separate from student and teacher authorization. Administrator access tokens carry `account_type=admin`; the API authorization handler rejects every other account type before looking up permissions.

## Protecting an endpoint

Use the endpoint convention with a concrete permission code:

```csharp
group.MapPost("/courses/{courseId:guid}/publish", PublishCourse)
    .RequireAdminPermission("courses.publish");
```

The convention creates a named authorization policy. The policy provider requires an authenticated bearer token and adds an `AdminPermissionRequirement`. The handler then reads the current effective permissions from SQL Server.

## Permission-code format

Permission codes are normalized to lowercase and follow this grammar:

- First character: lowercase ASCII letter.
- Remaining characters: lowercase ASCII letters or digits.
- Subsequent segments may be separated by `.`, `:`, `_`, or `-`.
- Maximum length: 100 characters.
- The wildcard `*` is reserved for the initial system-owner bootstrap and must never be used as an endpoint permission.

Examples: `courses.read`, `courses.publish`, `teachers:approve`, `reports_export`.

## Evaluation rules

- The administrator account must exist and be Active.
- At least one active role assignment and active grant must provide the requested permission.
- Revoked role assignments and grants are excluded immediately from subsequent permission lookups.
- The reserved wildcard grant satisfies concrete permission requirements for the initial SuperAdmin.
- The domain-level `AdminRolePermission.Grant` factory rejects `*`; the sole wildcard grant is inserted by the controlled RBAC migration for the built-in SuperAdmin role.
- Every ordinary `AdminRolePermission.Grant` call requires a non-empty `grantedByAdminAccountId`; the migration's initial wildcard grant is inserted only by the controlled bootstrap SQL and does not use the ordinary domain factory.
- Revoking an ordinary role assignment or permission grant requires a non-empty revoking administrator ID and a non-empty reason (maximum 300 characters). Both values are persisted with the revocation timestamp; the original grant/assignment record is retained rather than deleted.
- Revocation actor IDs are foreign-keyed to administrator accounts with restricted deletion, preserving attribution even if an account is later disabled. Bootstrap-created assignments may have no assigning actor, but any later revocation must have an authenticated administrator actor.
- Student and teacher tokens cannot satisfy administrator permission requirements, even if their IDs happen to match an administrator ID.
- If the authorization repository/handler is not registered, the policy cannot succeed; it fails closed.

## Operational boundary

This PR provides the policy mechanism, not the final business role matrix. Do not attach permissions to business endpoints until the approved role/permission matrix and delegation rules are implemented. Role-management endpoints, delegation ceilings, step-up MFA, and privileged-operation audit events remain separate work.

Access tokens are short-lived (15 minutes) and include the administrator session ID (`sid`). Every permission-protected request checks that the matching SQL Server session is still active, unrevoked, unexpired, and within the 30-day inactivity window. The `/api/v1/admin-auth/me/permissions` endpoint performs the same check. Revoking a session therefore blocks subsequent administrator API requests even while an already-issued access token remains cryptographically unexpired.

## RBAC delegation governance

The required security invariants and implementation boundary for future administrator role/permission mutations are specified in [ADR-005](../architecture/ADR-005-admin-rbac-delegation-governance.md). In particular:

- Effective permission possession is not, by itself, delegation authority.
- Actor and active session identity must come from the validated server-side principal.
- Ordinary flows must not grant the reserved wildcard or protected system roles, and must prevent self-escalation and changes to peers or superiors.
- The mutation, policy re-check, and structured audit append must share one serializable transaction; audit failure must roll back the mutation.
- Until the business role hierarchy, permission matrix, and delegation eligibility are approved, role-management endpoints must remain unavailable and ambiguous policy decisions must fail closed.

The existing revocation actor/reason fields preserve attribution for role-assignment and permission-grant revocations. They do not yet constitute the complete structured RBAC audit event contract described in ADR-005.

## Structured RBAC audit event foundation

Migration `202612270012_AddStructuredRbacAuditAttribution` adds nullable attribution columns to the existing append-only `identity.SecurityAuditEvents` table, preserving compatibility with earlier authentication events. The RBAC factory writes a fixed `rbac.mutation` event type and requires actor, target, resource, reason, correlation ID, operation, and outcome. Actor and target administrator IDs, plus an optional actor session, are protected by restricted foreign keys. Indexes support actor/target timelines and correlation lookup.

The structured factory trims bounded text and rejects empty identifiers, reasons, and overlength values. It also enforces operation/resource pairing (role-assignment operations can only identify role-assignment resources; permission-grant operations can only identify permission-grant resources) and normalizes the optional source descriptor. Audit target attribution distinguishes the affected administrator account for role assignments from the affected role for permission grants; these two target types are mutually exclusive and the role target is protected by a foreign key. It intentionally has no fields for passwords, authenticator secrets, recovery codes, or tokens. The existing database trigger continues to reject updates and deletes.

The repository appends through the same DbContext. Callers must execute the RBAC mutation and audit append inside one `IAdminIdentityTransaction`; do not commit the mutation before appending its audit event. SQL Server integration coverage verifies structured attribution persistence and that an invalid audit actor FK rolls back a preceding RBAC grant revocation.

This is the event-storage foundation only. It does not expose role-management APIs or authorize delegation. The service must still derive actor/session from a trusted server-side principal and enforce ADR-005 before any mutation path is added.
