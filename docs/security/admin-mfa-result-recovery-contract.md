# Administrator MFA replacement result-recovery contract

- Status: Partially implemented; not production-ready.
- Implemented on the current feature branch: challenge-bound handle validation on confirmation; encrypted result entity/table and manual migration; AES-256-GCM protector with a dedicated key ring and active-key selection; transactional result insertion; five-minute expiry checks; periodic expired-row cleanup; retrieval-time validation of session/account status and session/token binding; application-level success/denial retrieval audit events.
- SQL Server integration coverage now includes successful MFA replacement persisting exactly one encrypted result that can be recovered, plus repeated retrieval checks for valid, expired, revoked-session, and suspended-account scenarios. Valid repeated retrievals preserve the same session credentials and recovery codes; denied retrievals are audited and the stored encrypted record remains unchanged. This is service/repository-level SQL Server coverage, not end-to-end HTTP recovery coverage.
- Not implemented: anonymous retrieval HTTP route (intentionally withheld) and complete SQL Server/API integration coverage for the full HTTP recovery flow. The SQL Server-backed distributed limiter, four-bucket atomic policy, endpoint-filter coverage for existing identity routes, and trusted-proxy IP/CIDR allowlisting are implemented and covered by tests. Production load testing, monitoring/alerting validation, and deployment-specific proxy-topology verification remain release gates. Retrieval success and denial audit events are implemented in the application service; route-level behavior remains gated with the route.
- Related decision: [ADR-004](../architecture/ADR-004-admin-mfa-recovery.md).
- Scope: recovery of the new refresh token and one-time recovery codes if the MFA-confirmation HTTP response is lost after its SQL transaction commits.

## Security model

The recovery handle is a 256-bit random bearer capability. Possession of it authorizes retrieval of the encrypted result during a short validity window. It is not an administrator access token and must not authorize any other operation.

The handle is generated when the replacement challenge begins. Only its SHA-256 hash is stored, bound to the specific administrator and challenge. The raw handle is returned once in the no-store begin response and must be retained by the client until the result has been safely received. It must not be put in a URL, query string, log, crash report, analytics event, or support ticket.

The confirmation request must present the same handle. The server validates the handle hash against the current unexpired challenge before attempting factor replacement. The account rowversion and serializable transaction remain the concurrency boundary; a stale challenge update must fail rather than commit. The confirmation response includes the same handle only if needed by the client contract; prefer requiring the client to retain the begin handle so the bearer capability is not unnecessarily echoed.

## Proposed API

### Begin

`POST /api/v1/admin-auth/mfa/replacement/begin`

Authentication: active administrator session plus `admin.security.manage-mfa`.

Request:
- `password`
- exactly one of `currentTotpCode` or `recoveryCode`

Response (no-store):
- `secret`
- `provisioningUri`
- `recoveryHandle`
- `expiresAt` (challenge expiry; currently 10 minutes)

The handle is returned once and never persisted in plaintext.

### Confirm

`POST /api/v1/admin-auth/mfa/replacement/confirm`

Authentication: active administrator session plus `admin.security.manage-mfa`.

Request:
- `password`
- exactly one of `currentTotpCode` or `recoveryCode`
- `newTotpCode`
- `recoveryHandle`
- optional `deviceLabel`

On success, the server atomically activates the new authenticator, rotates recovery codes, revokes old sessions, creates the new session, and inserts the encrypted result record. The ordinary response includes the session credentials and plaintext recovery codes and uses `Cache-Control: no-store`.

### Retrieve result

`POST /api/v1/admin-auth/mfa/replacement/result`

Authentication: anonymous at the HTTP layer; authorization is possession of the 256-bit recovery handle. The endpoint must have its own strict distributed rate limit and generic failure response. The route is intentionally not mapped yet; only the application-level retrieval operation exists.

Request:
- `recoveryHandle`

Response (no-store):
- `sessionId`
- `refreshToken`
- `refreshTokenExpiresAt`
- `accessToken` (new short-lived access token for the same still-active replacement session)
- `accessTokenExpiresAt`
- `recoveryCodes`

The same result is returned on repeated requests during the five-minute result window. Do not consume the record on first read: the retrieval response itself can also be lost. Once the window expires, retrieval fails even if the cleanup worker has not yet deleted the row.

## Persistence contract

### Challenge binding

The current administrator MFA replacement challenge must gain a nullable fixed-length hash field for the recovery handle. The hash must be cleared when the challenge expires, is replaced, or is successfully confirmed. The handle is bound to the account and challenge lifetime; a handle from a previous or superseded challenge must not work.

### Result record

A dedicated table in the `identity` schema should contain:
- result ID (GUID primary key)
- administrator account ID (FK with restrictive delete behavior)
- unique fixed-length recovery-handle hash
- ciphertext, nonce, and authentication tag (or a single versioned envelope)
- encryption key identifier
- created-at and expires-at timestamps
- optional retrieval count and last-retrieved-at metadata, which must not be used as a single-read gate

The table must not contain plaintext refresh tokens or recovery codes. Add an index for expiry cleanup and a unique index on the handle hash.

### Encryption

Use AES-256-GCM with dedicated 32-byte keys under `AdminSecurity:MfaRecoveryResultEncryption:Keys:<keyId>`, selected by `AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId`. Do not reuse the TOTP encryption key. Key IDs are restricted to ASCII letters, digits, dot, underscore, and hyphen (max 100 chars). Associated data binds the result ID, administrator ID, and expiry. Encryption uses the active key; decryption uses the persisted key ID, enabling overlapping-key rotation. Missing/unknown keys, wrong-length keys, and authentication-tag failures fail closed.

All key material must be shared across API instances and provisioned through the deployment secret manager; never commit key values. Rotation procedure: provision both old and new key IDs on all instances; switch `ActiveKeyId` to the new ID; retain the old key through the maximum five-minute result TTL plus cleanup/rollout safety margin; confirm no rows remain referencing it, then remove it. If key configuration is absent or invalid, fail closed; never persist plaintext as a fallback.

## Atomicity and concurrency

Within the same serializable SQL transaction:
1. Validate the challenge-bound recovery-handle hash and challenge expiry.
2. Consume exactly one old factor proof.
3. Validate and activate the pending authenticator.
4. Rotate recovery codes.
5. Revoke all old sessions.
6. Create the replacement session and refresh token.
7. Encrypt the exact response payload and insert the result record.
8. Append audit records.

Any failure, including encryption, result insertion, session creation, or audit insertion, must roll back all changes. The unique handle-hash constraint and account row-version/transaction boundary must ensure that concurrent confirmation produces exactly one replacement and one result record.

Concurrent result retrieval is read-only. Multiple valid retrievals during the window may return the same payload. Retrieval must never rotate the refresh token, extend the expiry, or recreate recovery codes.

## Audit and throttling

Record successful retrieval and rejected retrieval using generic event types. Never record the raw handle, its full hash, ciphertext, access/refresh tokens, TOTP values, or recovery codes. Unknown, expired, malformed, and wrong-challenge handles should produce indistinguishable client responses.

The API now uses a SQL Server-backed distributed limiter with atomic source-network, identifier, action, and global buckets. Forwarded client addresses are accepted only from configured trusted proxy IPs or CIDR networks, with a bounded forward limit. Do not expose this anonymous bearer-capability endpoint until API-level tests cover generic failures, no-store responses, route throttling, and secret-safe audit behavior, and production load testing plus monitoring/alerting validation are complete.

## Required tests before implementation can be called complete

- Successful confirmation inserts one decryptable result record in the same transaction.
- Lost confirmation response is recovered with the begin handle.
- Repeated retrieval returns byte-for-byte equivalent session and recovery-code values.
- Retrieval response loss does not consume the result.
- Expired, unknown, malformed, wrong-account, and superseded-challenge handles are rejected generically.
- Ciphertext, nonce, tag, associated-data, and key-ID tampering fail closed.
- Missing, malformed, wrong-length, and unknown encryption keys fail closed.
- Concurrent confirmation yields exactly one replacement and one result.
- Concurrent retrievals do not mutate the record or rotate credentials.
- Result insertion, encryption, session creation, and audit failures roll back the entire confirmation transaction.
- Expired-result cleanup deletes only expired rows and retrieval rejects expired rows before cleanup.
- API tests verify no-store headers, no secret leakage in logs/audit, and strict rate limiting.

## Implementation gate

The branch contains persistence and encryption, SQL-backed distributed rate limiting, trusted-proxy IP/CIDR enforcement, service-level retrieval auditing, and SQL Server integration tests for successful encrypted-result persistence/recovery plus repeated valid/invalid retrieval scenarios. The complete recovery flow is not ready for deployment. Keep the anonymous retrieval route disabled until end-to-end SQL Server/API tests cover success, repeated retrieval, expiry, generic failure equivalence, no-store headers, route throttling, and audit secrecy. Production load testing, monitoring/alerting validation, and deployment-specific proxy-topology verification are also required. The repository uses explicit migration classes without an EF model snapshot.
