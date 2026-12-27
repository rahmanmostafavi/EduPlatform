# Student and Teacher Session/Audit Atomicity

## Implementation contract

Student and teacher session application services execute session mutations and their corresponding security-audit writes through the shared `IIdentityTransaction` boundary.

The infrastructure transaction uses Serializable isolation. Nested operations participate in the current DbContext transaction; only the outer operation commits or rolls back. Student and teacher device-limit repositories therefore open a local Serializable transaction only when no ambient transaction exists.

The transaction includes:
- Session creation and its `session.created` / `teacher.session.created` audit event.
- Refresh-token rotation, consumed-token history, replay-driven token-family revocation, and the corresponding audit event.
- Logout and explicit session revocation with their audit events.

Audit persistence failure must abort the outer transaction. The application service must not return a newly issued refresh token unless the transaction containing both the session mutation and its audit event commits.

## Transaction result policy

- Session creation commits only when a session was created.
- Refresh operations commit even when returning no session, because replay detection may have revoked the token family and recorded an audit event.
- Logout commits only when a session was revoked.
- Explicit revocation commits together with its audit event.

## Repository participation

`StudentSessionRepository.AddWithinDeviceLimitAsync` and `TeacherSessionRepository.AddWithinDeviceLimitAsync` preserve Serializable device-limit enforcement while joining an existing transaction. They must not create or commit a nested transaction when an outer identity operation already owns one.

## Validation still required

SQL Server integration coverage is implemented in `StudentTeacherSessionAuditSqlServerTests`: it forces audit insert failures for both identity types, verifies session and audit rows roll back, then verifies successful operations persist both records. The test is executed by the dedicated SQL Server CI job. Broader refresh/logout rollback coverage and concurrent refresh verification remain required.
