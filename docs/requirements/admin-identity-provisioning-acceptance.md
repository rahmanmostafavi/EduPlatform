# Administrator Identity & Secure Provisioning — Acceptance Criteria

Status: engineering specification for the approved SEC-000001 requirement. This document defines the security boundary and acceptance gates; it does not claim that administrator authentication or provisioning is implemented.

## 1. Security boundary

- Administrator identities are separate from student accounts and teacher accounts. No student or teacher token may be accepted as an administrator credential.
- Administrator authentication and authorization are enforced by the backend. Hiding web UI controls is not an authorization boundary.
- No public administrator registration, invitation-acceptance shortcut, or unauthenticated account-provisioning endpoint is permitted.
- Administrator access requires MFA. A password-only administrator session is never sufficient for privileged operations.
- Every privileged action is attributable to one stable administrator identity and is audit-recorded.
- The first administrator is bootstrapped through a controlled deployment/operations procedure, not through a public HTTP endpoint.
- Secrets, password material, MFA seeds, recovery codes, access tokens, and refresh tokens are never written to audit events or application logs.

## 2. Identity lifecycle

- **ADM-AC-001**: An administrator has a stable, non-reassignable identifier, unique normalized login identifier, status, creation time, and security metadata.
- **ADM-AC-002**: Supported statuses are PendingActivation, Active, Suspended, and Disabled; invalid transitions are rejected.
- **ADM-AC-003**: Only an already authenticated administrator with the explicit provisioning permission may create another administrator, subject to step-up MFA.
- **ADM-AC-004**: The initial administrator is created only by an out-of-band bootstrap command or controlled deployment operation. The bootstrap secret is one-time, short-lived, and never committed to source control.
- **ADM-AC-005**: Administrator creation requires a named person/account identifier, an explicit role assignment, and an activation flow; no default superuser is silently created.
- **ADM-AC-006**: Suspension and disablement revoke all refresh sessions immediately. Protected requests must reject access tokens belonging to suspended/disabled accounts within the documented revocation window.
- **ADM-AC-007**: Recovery and reactivation require an audited, separately authorized workflow; a suspended administrator cannot reactivate themselves.

## 3. Authentication and MFA

- **ADM-AC-008**: Administrator login is independent from student phone-OTP and teacher phone-OTP login.
- **ADM-AC-009**: A privileged session is issued only after successful primary authentication and successful MFA verification.
- **ADM-AC-010**: MFA enrollment is mandatory before privileged access. Enrollment is confirmed by a fresh challenge, not merely by generating a secret.
- **ADM-AC-011**: MFA recovery uses one-time recovery codes or a separately controlled operator-assisted recovery process; recovery actions are rate-limited and audited.
- **ADM-AC-012**: MFA secrets are encrypted at rest using deployment-managed key material; plaintext secrets are never returned after enrollment confirmation.
- **ADM-AC-013**: Login, MFA challenge, recovery, and enrollment endpoints use account- and network-aware rate limits and generic responses that do not disclose account existence.
- **ADM-AC-014**: Privileged actions can require recent MFA (step-up authentication), with a bounded freshness window enforced server-side.
- **ADM-AC-015**: Refresh-token rotation, replay detection, session limits, logout, and revocation follow the same security guarantees as the approved identity-session baseline, with administrator-specific policy.

## 4. Authorization and roles

- **ADM-AC-016**: Authorization uses explicit permissions and server-side policies; role names alone must not be scattered as ad-hoc string checks throughout endpoints.
- **ADM-AC-017**: The initial role/permission matrix is documented and reviewed before endpoint implementation. At minimum, content review/publication, account provisioning, support access, and finance/refund operations are separated.
- **ADM-AC-018**: Least privilege is the default. New administrator accounts receive no permissions beyond the explicitly assigned role.
- **ADM-AC-019**: High-impact operations (administrator provisioning, role changes, account suspension, course publication override, payment/refund adjustment, and security configuration) require step-up MFA and a mandatory audit reason where applicable.
- **ADM-AC-020**: A user cannot grant permissions they do not possess, assign a role with greater privilege than their own delegation ceiling, or remove the last active emergency administrator.
- **ADM-AC-021**: Teacher and student endpoints reject administrator tokens unless a route explicitly documents a cross-role capability; administrator endpoints reject teacher/student tokens.

## 5. Audit, persistence, and operational controls

- **ADM-AC-022**: Audit events include actor ID, action, target type/ID, UTC timestamp, outcome, correlation ID, and reason for high-impact actions.
- **ADM-AC-023**: Audit history is append-only for application identities; ordinary administrators cannot edit or delete security audit records.
- **ADM-AC-024**: Administrator identity, role grants, MFA enrollment, recovery-code consumption, sessions, and audit events have explicit SQL Server constraints and indexes.
- **ADM-AC-025**: Concurrent role changes and session revocation use optimistic concurrency or transactional enforcement to prevent stale privilege updates.
- **ADM-AC-026**: Bootstrap and secret-rotation procedures are documented and tested in a non-production environment before production use.
- **ADM-AC-027**: Logs and audit data are scrubbed of passwords, OTPs, MFA seeds, recovery codes, and bearer/refresh tokens.
- **ADM-AC-028**: Backup/restore procedures preserve administrator identity and audit integrity; emergency access is tested without creating a permanent backdoor.

## 6. Required automated tests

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

## 7. Decisions required before production implementation

The following are intentionally not guessed by this specification and must be selected before implementing the corresponding production adapters:
1. Primary administrator credential method and password policy (or an approved enterprise identity provider).
2. MFA mechanism and recovery ownership (TOTP, WebAuthn/passkeys, or an approved combination).
3. Initial role/permission matrix and who may delegate each permission.
4. Operational owner and exact controls for the one-time bootstrap procedure.
5. Key-management mechanism for MFA-secret encryption and recovery material.

## 8. Production readiness gate

Administrator identity is not production-ready until all criteria above are implemented, SQL Server migrations are exercised against a real SQL Server instance, bootstrap/recovery are rehearsed in staging, and security tests pass. Teacher account provisioning remains disabled until this gate is met.
