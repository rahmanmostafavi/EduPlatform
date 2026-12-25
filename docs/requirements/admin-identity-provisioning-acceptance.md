# Administrator Identity & Secure Provisioning — Acceptance Criteria

Status: approved security specification for SEC-000001. The credential and MFA decisions below were confirmed by the product owner on 2026-12-25. This document defines acceptance gates; it does not claim that administrator authentication or provisioning is implemented.

## 1. Approved authentication decisions

- Primary login: a unique administrator username plus password, independent from student phone-OTP and teacher phone-OTP login.
- Initial bootstrap username: `admin`. This is an identifier only; no password is stored in this repository or shared through chat.
- Password policy: a unique password with at least 16 characters. It must be securely hashed using a vetted password-hashing implementation; plaintext passwords must never be stored, logged, or committed.
- MFA: TOTP compatible with Google Authenticator. MFA enrollment must be confirmed by verifying a fresh code before privileged access is enabled.
- Recovery: issue 10 one-time recovery codes after MFA enrollment. Store only cryptographic hashes; each code can be consumed once. Recovery is rate-limited and audited.
- Privileged access is never granted by password-only authentication. No student or teacher token may be accepted as an administrator credential.

## 2. Security boundary

- Administrator identities are separate from student accounts and teacher accounts.
- Administrator authentication and authorization are enforced by the backend. Hiding web UI controls is not an authorization boundary.
- No public administrator registration, invitation-acceptance shortcut, or unauthenticated account-provisioning endpoint is permitted.
- Every privileged action is attributable to one stable administrator identity and is audit-recorded.
- The first administrator is bootstrapped through a controlled deployment/operations procedure, not through a public HTTP endpoint.
- Secrets, password material, MFA seeds, recovery codes, access tokens, and refresh tokens are never written to audit events or application logs.

## 3. Identity lifecycle

- **ADM-AC-001**: An administrator has a stable, non-reassignable identifier, unique normalized login identifier, status, creation time, and security metadata.
- **ADM-AC-002**: Supported statuses are PendingActivation, Active, Suspended, and Disabled; invalid transitions are rejected.
- **ADM-AC-003**: Only an already authenticated administrator with the explicit provisioning permission may create another administrator, subject to step-up MFA.
- **ADM-AC-004**: The initial administrator is created only by an out-of-band bootstrap command or controlled deployment operation. The bootstrap secret is one-time, short-lived, and never committed to source control.
- **ADM-AC-005**: Administrator creation requires a named person/account identifier, an explicit role assignment, and an activation flow; no default superuser is silently created.
- **ADM-AC-006**: Suspension and disablement revoke all refresh sessions immediately. Protected requests must reject access tokens belonging to suspended/disabled accounts within the documented revocation window.
- **ADM-AC-007**: Recovery and reactivation require an audited, separately authorized workflow; a suspended administrator cannot reactivate themselves.

## 4. Authentication, MFA, and sessions

- **ADM-AC-008**: Administrator login uses username/password and is independent from student and teacher phone-OTP login.
- **ADM-AC-009**: A privileged session is issued only after successful primary authentication and successful TOTP verification.
- **ADM-AC-010**: MFA enrollment is mandatory before privileged access. Enrollment is confirmed by a fresh TOTP challenge, not merely by generating a secret.
- **ADM-AC-011**: Ten one-time recovery codes are generated after enrollment; only hashes are stored and each code is single-use.
- **ADM-AC-012**: MFA secrets are encrypted at rest using deployment-managed key material; plaintext secrets are never returned after enrollment confirmation.
- **ADM-AC-013**: Login, MFA challenge, recovery, and enrollment endpoints use account- and network-aware rate limits and generic responses that do not disclose account existence.
- **ADM-AC-014**: Privileged actions can require recent MFA (step-up authentication), with a bounded freshness window enforced server-side.
- **ADM-AC-015**: Access tokens expire after 15 minutes. Refresh tokens are opaque, stored hashed, rotated on use, and protected against replay; logout and revocation are supported.

## 5. Authorization and roles

- **ADM-AC-016**: Authorization uses explicit permissions and server-side policies; role names alone must not be scattered as ad-hoc string checks throughout endpoints.
- **ADM-AC-017**: The initial role/permission matrix and delegation ceilings must be documented and approved before privileged business endpoints are implemented.
- **ADM-AC-018**: Least privilege is the default. New administrator accounts receive no permissions beyond the explicitly assigned role.
- **ADM-AC-019**: High-impact operations (administrator provisioning, role changes, account suspension, course publication override, payment/refund adjustment, and security configuration) require step-up MFA and a mandatory audit reason where applicable.
- **ADM-AC-020**: A user cannot grant permissions they do not possess, assign a role with greater privilege than their own delegation ceiling, or remove the last active emergency administrator.
- **ADM-AC-021**: Teacher and student endpoints reject administrator tokens unless a route explicitly documents a cross-role capability; administrator endpoints reject teacher/student tokens.

## 6. Audit, persistence, and operational controls

- **ADM-AC-022**: Audit events include actor ID, action, target type/ID, UTC timestamp, outcome, correlation ID, and reason for high-impact actions.
- **ADM-AC-023**: Audit history is append-only for application identities; ordinary administrators cannot edit or delete security audit records.
- **ADM-AC-024**: Administrator identity, role grants, MFA enrollment, recovery-code consumption, sessions, and audit events have explicit SQL Server constraints and indexes.
- **ADM-AC-025**: Concurrent role changes and session revocation use optimistic concurrency or transactional enforcement to prevent stale privilege updates.
- **ADM-AC-026**: Bootstrap and secret-rotation procedures are documented and tested in a non-production environment before production use.
- **ADM-AC-027**: Logs and audit data are scrubbed of passwords, OTPs, MFA seeds, recovery codes, and bearer/refresh tokens.
- **ADM-AC-028**: Backup/restore procedures preserve administrator identity and audit integrity; emergency access is tested without creating a permanent backdoor.

## 7. Required automated tests

- **ADM-QA-001**: Student and teacher access tokens receive 403 on every administrator-protected route.
- **ADM-QA-002**: Missing, invalid, expired, or replayed MFA challenges never issue privileged sessions.
- **ADM-QA-003**: A suspended/disabled administrator cannot refresh or use an existing privileged session beyond the explicitly tested revocation window.
- **ADM-QA-004**: An administrator cannot grant a permission or role above their delegation ceiling.
- **ADM-QA-005**: No public or anonymous endpoint can create, activate, or elevate an administrator.
- **ADM-QA-006**: Bootstrap is one-time and cannot create a second initial administrator after successful completion.
- **ADM-QA-007**: MFA recovery codes are single-use, hashed at rest, and audited without recording their values.
- **ADM-QA-008**: High-impact actions require recent MFA and create immutable audit events.
- **ADM-QA-009**: SQL Server model tests verify uniqueness, foreign keys, concurrency tokens, and indexes.
- **ADM-QA-010**: CI builds and runs all affected backend tests; failed security tests block merge.

## 8. Decisions still open

1. The exact role/permission matrix and who may delegate each permission. Proposed role names (not yet approved): SuperAdmin, ContentManager, FinanceManager, SupportManager, SecurityAuditor.
2. The operational owner and exact controls for the one-time bootstrap procedure.
3. The deployment key-management mechanism for encrypting TOTP secrets and recovery material.

## 9. Production readiness gate

Administrator identity is not production-ready until all criteria above are implemented, SQL Server migrations are exercised against a real SQL Server instance, bootstrap/recovery are rehearsed in staging, and security tests pass. Teacher account provisioning remains disabled until this gate is met.
