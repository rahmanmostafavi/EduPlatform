# Refresh-token concurrency handling

Student and teacher refresh endpoints return HTTP 409 when SQL Server selects the request as a deadlock victim (error 1205).

A deadlock victim response does not prove that the refresh failed globally: a concurrent request may have committed the one-time token rotation. The losing client must therefore not blindly retry the old refresh token. Doing so can be interpreted as refresh-token reuse and revoke the entire token family.

Client requirements:
- Serialize refresh operations per session. At most one refresh request for a given refresh token may be in flight.
- If one request succeeds, persist and use the returned refresh token and access token atomically.
- If a request returns HTTP 409, use the credentials returned by the concurrently successful request if the client has them.
- If no successful response credentials are available, require the user to sign in again.
- Never retry the old refresh token after HTTP 409.

The endpoint response contains a generic concurrency message and does not expose SQL Server details. Administrator refresh already follows the same conflict behavior.
