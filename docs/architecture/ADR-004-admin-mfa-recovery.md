# ADR-004: Administrator MFA replacement and recovery

- Status: Proposed
- Date: 2026-12-26
- Scope: Administrator TOTP replacement, recovery-code rotation, and loss-of-factor recovery

## Context

The initial administrator bootstrap supports password creation and first-time TOTP enrollment. An administrator can sign in with a one-time recovery code, but the application currently has no supported flow to replace a lost authenticator or rotate recovery codes. Bootstrap intentionally refuses to reset an active account.

A normal authenticated browser session is not sufficient evidence to replace MFA: theft of that session must not become a permanent account-takeover path.

## Proposed in-product flow

### 1. Start replacement

Require all of the following:

- An authenticated administrator access token with an active server-side session.
- A dedicated permission, `admin.security.manage-mfa`, evaluated from current database-backed permissions and seeded by the administrator MFA migration.
- Fresh step-up verification of the administrator password and one currently valid factor: TOTP or an unused recovery code.
- Rate-limited attempts and generic failure responses that do not disclose which credential was incorrect.

The operation creates a pending encrypted TOTP secret with a 10-minute expiry. It must not disable the currently active authenticator at this stage. The API returns the plaintext secret and provisioning URI only in the begin response; confirmation accepts only the new TOTP code and reads the secret from encrypted server-side state. The pending secret is cleared after successful confirmation.

### 2. Confirm replacement and rotate recovery codes

Require fresh step-up verification again, including proof of the new authenticator by a valid TOTP code. In one SQL Server transaction:

1. Atomically claim the new TOTP time step, preventing replay and concurrent confirmation.
2. Replace the active encrypted TOTP secret only after successful verification and only while the server-side challenge remains unexpired.
3. Revoke every unconsumed recovery code from the previous set.
4. Persist hashes of a newly generated recovery-code set; never persist or audit plaintext codes.
5. Revoke every existing administrator session, including the session performing the operation.
6. Append a security audit event containing only actor/account identifiers, outcome, and event type.
7. Commit all changes together.

Only after the transaction commits may the API return the newly generated recovery codes once and establish a fresh administrator session. The response must not be cached. If fresh-session creation is part of the same transaction, it must be created only after the old sessions have been revoked and must not be revoked by the bulk operation.

Any failure before commit must leave the previous authenticator, recovery codes, and sessions unchanged. Concurrency must be enforced in SQL Server, not only in application memory.

## Recovery when all factors are unavailable

If the administrator has lost the authenticator and all recovery codes, there is no self-service HTTP reset. The proposed fallback is an out-of-band, documented recovery process requiring independent identity verification and dual control by separately authorized operators. It must not rely solely on an existing browser session, a password, or ad hoc SQL changes.

The exact operator roles, identity-verification evidence, approval records, and break-glass custody process remain deployment/governance decisions. Until those are approved and implemented, privileged administration must stop and the incident must be escalated to the designated system owner and security/database operators.

## Security and verification requirements

- Store TOTP secrets encrypted and recovery codes as one-way hashes.
- Never include passwords, TOTP values, provisioning URIs, secrets, or recovery codes in logs, audit records, exceptions, or telemetry.
- Apply account-aware and distributed throttling in addition to the current process-local IP limiter.
- Use row-version/conditional updates and unique constraints to prevent concurrent enrollment, duplicate code use, and replay.
- Revoke all previous sessions after successful factor replacement; issue a new session only after commit.
- Add SQL Server integration tests for concurrent confirmation, TOTP replay, recovery-code invalidation, old-session revocation, audit failure rollback, and failure during fresh-session creation.
- Test authorization denial for non-admin identities, inactive sessions, and administrators lacking the dedicated permission.

## Implementation status

The current branch now includes the dedicated permission and route policy, encrypted 10-minute pending challenge storage, server-bound confirmation, recovery-code rotation, session revocation, fresh-session issuance, and unit plus SQL Server failure-injection coverage. CI validation is tracked in PR #3. The out-of-band all-factors-lost governance process remains a documented operational limitation, not an in-product feature.

## Consequences

This approach prevents a stolen session alone from replacing the administrator's factors and ensures the previous recovery material cannot remain valid after rotation. It deliberately makes total loss of all factors an operator-governed incident rather than a convenient but unsafe self-service reset.

This ADR is proposed architecture, not a claim that the workflow is implemented. Endpoint contracts, permission seeding, operator governance, and production-grade distributed throttling remain to be implemented and reviewed.
