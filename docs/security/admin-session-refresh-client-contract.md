# Administrator Refresh-Token Client Contract

## Scope

This contract applies to `POST /api/v1/admin-auth/session/refresh` and clients that refresh an administrator session. It documents the server behavior when concurrent refresh requests contend for the same session.

## Required client behavior

1. A client must serialize refresh operations per administrator session. At most one refresh request for a given session may be in flight at a time.
2. On a successful response, the client must atomically replace the stored access token and refresh token with the returned pair. The previous refresh token must not be used again.
3. A client must not automatically retry the old refresh token after receiving `409 Conflict`. The competing request may already have committed a rotation; replaying the old token can trigger token-family revocation.
4. If a concurrent refresh returns `409 Conflict`, the client should continue with the credentials returned by the successful concurrent request. If that successful response and its credentials are unavailable, the client must require a fresh administrator sign-in.
5. The client must not run parallel refresh requests from multiple tabs, windows, background workers, or API-call interceptors without a shared per-session serialization mechanism.

## Relevant HTTP outcomes

| Status | Meaning | Client action |
| --- | --- | --- |
| `200 OK` | Refresh succeeded; a new access-token and refresh-token pair was issued. | Persist the returned pair atomically and discard the old refresh token. |
| `401 Unauthorized` | The supplied refresh token is invalid, expired, revoked, or otherwise unusable. | Require administrator sign-in; do not retry the same token. |
| `409 Conflict` | The server selected this refresh transaction as a SQL Server deadlock victim while a concurrent refresh may have succeeded. | Do not retry the old token. Use the successful request's returned credentials, or require sign-in if they are unavailable. |
| `503 Service Unavailable` | Administrator session or token-signing service is not configured. | Treat as a service/configuration failure; do not interpret it as an invalid password or refresh token. |

## Security requirements

- Refresh tokens are bearer credentials. Store them only in the approved protected client storage and never write them to logs, analytics, crash reports, or telemetry.
- Do not expose refresh tokens to browser script contexts or other untrusted components.
- A refresh response must not be cached. The API sets `Cache-Control: no-store`.
- Do not infer that a `409` means the session is revoked. The response indicates a concurrency conflict; the client must use the successful request's credential pair when available.
- Server-side refresh-token reuse detection remains authoritative and may revoke the token family when an already-consumed token is presented.

## Operational note

The server intentionally does not retry a deadlock-victim refresh transaction. A blind retry with the old refresh token is unsafe because the competing transaction may already have committed. Client-side refresh serialization is therefore mandatory, not merely an optimization.


## Administrator session inventory

An authenticated administrator can request `GET /api/v1/admin-auth/sessions` to list the active sessions belonging to the administrator account identified by the access token.

- The endpoint requires an authenticated administrator identity and verifies that the calling session is still active before returning data.
- The account ID is taken from the validated access-token claims; clients cannot supply another account ID.
- Results include session ID, device label, creation time, last activity time, and refresh-token expiration time.
- Revoked, expired, and inactive sessions are excluded. The response is scoped to the current administrator account.
- After `POST /api/v1/admin-auth/session/logout-all` succeeds, the calling session is revoked too. The old access token must no longer be used to call the session inventory endpoint; the administrator must sign in again.

The session inventory is informational. It does not expose refresh-token material or permit another session to be revoked individually.
