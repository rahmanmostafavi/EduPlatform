# Student Refresh-Token Lost-Response Recovery Contract

Status: Implemented on the feature branch. The refresh API, EF migration, AES-256-GCM protector, replay-safe retry service flow, Android request-ID persistence, protector tests, and a SQL Server lost-response integration test are present. Build/test validation is tracked in the PR.

## Problem

A refresh request rotates the server-side token and commits the replacement hash, consumed-token history, and audit event atomically. If the HTTP response is lost after commit, the client only has the consumed token. A retry is currently indistinguishable from theft and correctly triggers token-family revocation. This is secure against replay but unnecessarily signs out a legitimate client on transient network failure.

## Security invariants

1. A consumed refresh token is never accepted merely because it was used before.
2. A retry is recoverable only when it presents both the same consumed refresh token and the exact same client-generated refresh request ID.
3. Reuse of that token with a different request ID remains a replay signal and revokes the token family.
4. Recovery is time-bounded (initial target: 120 seconds from the original rotation) and requires the account and session to remain active, unrevoked, and within their normal lifetime/inactivity limits.
5. The replacement refresh token is never stored in plaintext. Only an authenticated-encryption payload is persisted.
6. The original rotation, consumed-token record, encrypted recovery payload, and success audit must commit atomically.
7. Recovery must not extend refresh-token lifetime or alter the original rotation timestamps.
8. Missing/invalid encryption keys fail closed. No fallback to plaintext or hash-only recovery is allowed.
9. A recovery record that is expired or cannot be decrypted does not authorize token reuse. The client must sign in again; a different request ID still follows normal replay handling.
10. No endpoint or client change is considered complete until SQL Server verifies transactionality and concurrency behavior.

## Request contract

POST /api/v1/identity/session/refresh accepts:
- refreshToken: the current opaque refresh token.
- refreshRequestId: a client-generated UUID (v4) created once for a logical refresh attempt.

The mobile client securely persists the request ID before sending the request. On timeout, transport failure, or app restart, it retries with the same refresh token and request ID. It clears the request ID only after a valid successful response has been durably persisted, or after a definitive unauthorized response. A new sign-in replaces the pending request state.

## Persistence model

Extend the consumed student refresh-token record with nullable recovery fields to preserve compatibility with existing rows:
- request ID (UUID),
- encrypted replacement refresh token,
- 12-byte AES-GCM nonce,
- 16-byte AES-GCM authentication tag,
- encryption key ID,
- recovery expiry timestamp.

Add a filtered unique index for non-null request IDs. The consumed token hash remains the primary key. Existing consumed-token rows remain replay-detection-only and are never recoverable.

## Cryptographic contract

Use AES-256-GCM with a dedicated configuration key ring and active key ID, following the established admin MFA recovery protector's key-rotation pattern without sharing its purpose or key material.

Associated data must bind at least:
- consumed token hash,
- student session ID,
- token-family ID,
- student account ID,
- refresh request ID,
- recovery expiry.

Use a cryptographically random 96-bit nonce for every encryption. Keep old decryption keys configured until all recovery records encrypted with them have expired and cleanup has removed them.

## Server algorithm

1. Validate token length and UUID request ID before database work.
2. Look up the token hash in current sessions.
3. If current: verify active account and session, generate replacement token, encrypt it, and atomically rotate the session while inserting consumed history and audit data including the recovery metadata.
4. If the one-time rotation loses a concurrency race, reload the consumed record in a fresh persistence context/transaction.
5. If the consumed record's request ID matches exactly and its recovery window is still valid, verify the referenced session and account are still usable, decrypt the replacement token, and return it without changing persisted state.
6. If the request ID differs, preserve current replay behavior and revoke the token family with a security audit event.
7. If the request ID matches but recovery has expired or is unavailable, deny and require sign-in; do not reveal cryptographic/configuration details to the client.
8. Re-issuing the access token during a successful recovery is allowed; the refresh token and its original expiry must be identical to the first response.

## Required tests

### Unit/API
- Missing, malformed, and non-UUID request IDs are rejected as client errors.
- First refresh persists only ciphertext, nonce, tag, key ID, request ID, and expiry; plaintext replacement token is absent from database state.
- Same token + same request ID within the window returns the exact same replacement refresh token.
- Same token + different request ID revokes the token family.
- Same request ID against a different consumed token cannot recover.
- Expired recovery does not return a token.
- Inactive account, revoked session, expired session, and inactivity timeout block recovery.
- Ciphertext, nonce, tag, AAD, or key-ID tampering fails closed.
- Missing/retired key fails closed.
- Access token issuance after recovery preserves account/session binding.
- Rate limiting still applies to every attempt.

### SQL Server integration
- Lost-response retry after committed rotation returns the original replacement token.
- Concurrent duplicate requests with the same token/request ID converge on one committed rotation and the same result.
- Concurrent requests with different request IDs produce one rotation and replay-family revocation.
- Rotation, encrypted recovery metadata, and audit are atomic under injected failure.
- Recovery after expiry is denied.
- Recovery is denied after logout, account suspension, session revocation, or token-family revocation.
- Filtered unique request-ID index prevents cross-token request-ID collisions.

### Android client
- Request ID is persisted before network dispatch.
- Timeout/5xx/network loss reuses the same request ID and refresh token.
- Process restart preserves the pending request ID.
- Logout invalidates pending refresh and clears pending request state.
- A delayed response cannot overwrite credentials after logout or a newer sign-in.
- Credentials and request ID are committed consistently after a valid response.

## Rollout and operations

- Add a forward-only EF migration; do not rewrite historical consumed-token rows.
- Configure a dedicated AES-256 key ring before enabling the endpoint contract.
- Keep the 120-second recovery TTL configurable only within a bounded safe range.
- Add cleanup for expired recovery ciphertext while retaining consumed-token hashes for the existing replay-detection retention policy.
- Monitor recovery success, mismatch/replay, expired recovery, decryption failure, and cleanup counts without logging raw tokens, request IDs, or ciphertext.
- Keep the endpoint contract and Android behavior unchanged until the full SQL Server integration suite passes in CI.


## Implementation notes and remaining gates

- Deployment key provisioning is documented in [student refresh recovery key management](../deployment/student-refresh-recovery-key-management.md). The dedicated key must be configured before production use.
- The recovery window is currently fixed at 120 seconds.
- Verified by SQL Server integration: a committed rotation can be retried with the same request ID and returns the identical replacement refresh token; using a different request ID revokes the token family.
- Verified by Android tests: a request ID is persisted before dispatch, retained after a lost response, reused on retry, and cleared after the rotated credentials are saved.
- SQL Server coverage now exercises simultaneous duplicate requests using the same request ID, a later retry after a lost response, different-ID replay revocation, and scrubbing expired recovery metadata while preserving the consumed-token hash.
- A hosted cleanup worker scrubs expired ciphertext, nonce, tag, key ID, and recovery expiry. It deliberately retains the request ID so a same-ID retry after expiry is denied without being misclassified as a different-ID replay; consumed-token hashes are also retained for replay detection.
- Still required before production: broader expiry/session-revocation boundary coverage, deployment monitoring/alerting validation, production load testing, and deployment-specific key/proxy verification.
