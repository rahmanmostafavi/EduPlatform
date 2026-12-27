# ADR-005: Administrator RBAC Delegation Governance

- Status: Proposed implementation contract
- Date: 2026-12-27
- Scope: administrator role and permission management
- Decision boundary: this ADR defines security invariants and technical boundaries. It does not approve the product role catalogue, role hierarchy, or permission matrix.

## Context

The current administrator authorization foundation evaluates effective permissions and records basic security events. It does not yet provide a complete role-management workflow. The existing `SecurityAuditEvent` fields (event type, account, session, outcome, source) are insufficient to explain a privileged RBAC mutation: actor, target, resource, operation, reason, and correlation are not represented as a structured contract.

Adding management endpoints before those controls exist would create an incomplete privilege boundary. This ADR therefore defines the contract that must be implemented before exposing role or permission mutation endpoints.

## Security invariants

1. **Authenticated actor:** every mutation derives the actor account and session from the validated server-side principal. Client-supplied actor identifiers are never trusted.
2. **Explicit delegation authority:** possession of a permission does not imply authority to delegate it. Delegation requires a separately defined delegation capability or policy.
3. **No reserved privilege delegation:** ordinary management flows cannot grant the reserved wildcard permission, assign or create protected system roles, or alter the initial bootstrap SuperAdmin grant.
4. **No self-escalation:** an actor cannot grant themselves roles or permissions, nor mutate their own privileged assignments through ordinary management flows.
5. **Peer and superior protection:** an actor cannot modify an account whose effective administrative authority is equal to or greater than the actor's. The concrete authority comparison requires an approved role/permission governance model; it must fail closed until that model exists.
6. **Target and resource validation:** target accounts, roles, permissions, and requested transitions must be resolved from persisted records. Unknown, revoked, reserved, or incompatible resources are rejected.
7. **Reasoned revocation:** revocations require a non-empty bounded reason and retain actor attribution and historical records.
8. **Atomicity:** authorization checks, mutation, and the corresponding audit append occur in one serializable transaction. Any failure rolls back the entire operation.
9. **Concurrency safety:** the transaction must re-evaluate actor authority and target state inside the transaction. A check performed before the transaction is not sufficient.
10. **Fail closed:** missing actor/session context, unavailable policy data, ambiguous hierarchy, or audit persistence failure rejects the mutation.

## Application service contract

Implement a single application boundary for privileged RBAC mutations. It should expose explicit use cases rather than a generic "set permissions" endpoint:

- Assign role to target
- Revoke role from target
- Grant permission to role
- Revoke permission from role

Each command carries only the target and requested resource identifiers plus a reason where required. Actor identity and session identity are supplied by trusted server-side request context, not command payloads.

The service must:
1. Validate actor and active session.
2. Begin or join the serializable identity transaction.
3. Reload actor, target, role/grant state, and effective authority inside the transaction.
4. Apply reserved-resource, self-change, peer/superior, and delegation-ceiling policies.
5. Persist the mutation with mandatory actor attribution.
6. Append a structured audit event in the same transaction.
7. Commit only when the complete operation succeeds.

The repository boundary must not expose a bypass that lets API handlers mutate role assignments or permission grants directly.

## Audit event contract

RBAC audit events must capture, at minimum:

- Actor administrator account ID and authenticated session ID
- Target administrator account ID for role-assignment changes, or target role ID for permission-grant changes (mutually exclusive)
- Operation name and outcome
- Resource type and stable resource identifier (role ID or normalized permission code)
- Bounded reason for revocation or administrative denial where supplied
- UTC occurrence timestamp
- Correlation/request identifier
- A safe, bounded source descriptor

Do not record passwords, TOTP values or secrets, recovery codes, access tokens, refresh tokens, or provisioning URIs. Denied attempts should be recorded without disclosing sensitive request material.

Audit storage must be append-only for application paths. The audit insert and RBAC mutation must share the same database transaction. Database permissions and operational controls must prevent ordinary application code from updating or deleting historical audit rows.

## Policy model and unresolved governance decisions

The following are intentionally **not** decided by this ADR:

- Business role names and role hierarchy
- The final permission catalogue and resource scopes
- Which roles or permissions are delegable, and by whom
- Whether authority is represented by explicit delegation grants, a role rank, or a combination
- Break-glass / dual-control recovery procedure for peer or superior accounts

Until these decisions are approved, the management API remains unavailable and the policy engine must reject mutations whose authority cannot be proven. Do not infer a hierarchy from role names, IDs, creation order, or the `IsSystem` flag.

## Required tests before management endpoints

- Actor identity is taken from trusted request context; spoofed payload actor is ignored/rejected.
- Actor cannot self-assign, self-grant, or self-revoke privileged access.
- Actor cannot change peer or superior accounts.
- Possessing a permission without delegation authority is insufficient.
- Wildcard and protected system roles cannot be granted through ordinary flows.
- Revocation requires actor and reason; historical row remains.
- Concurrent revocation/grant races cannot bypass policy or create duplicate active assignments.
- Audit failure rolls back the RBAC mutation.
- Denied attempts produce safe audit records.
- Unknown or ambiguous governance policy fails closed.
- Integration tests verify serializable behavior and persisted actor/target/resource attribution on SQL Server.

## Consequences

This contract intentionally delays role-management endpoints until the permission governance model is approved. It allows the domain and infrastructure foundations to evolve without embedding guessed business roles or creating a privilege-escalation path. The current PR remains a foundation PR; completion of this ADR is not a claim that RBAC delegation is implemented.
