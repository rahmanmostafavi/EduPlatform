# ADR-007 — Distributed Identity Rate Limiting and Trusted Proxy Boundaries

- **Status:** Accepted
- **Date:** 2026-12-28
- **Decision owners:** EduPlatform maintainers

## Context

The API currently registers the `identity-otp` rate-limit policy with an in-process fixed-window limiter partitioned by `HttpContext.Connection.RemoteIpAddress`. The policy is applied to student, teacher, and administrator identity endpoints, including sign-in, OTP issuance/verification, refresh, logout, and administrator MFA replacement.

This provides a useful single-process baseline, but it is not a production-grade abuse-control boundary when the API runs on multiple replicas:

- Each replica maintains independent counters, so requests distributed across replicas can exceed the intended aggregate limit.
- Behind a reverse proxy, `RemoteIpAddress` may identify the proxy rather than the client.
- Trusting arbitrary forwarded headers would allow clients to spoof their apparent source address.
- IP-only partitioning does not provide account-aware protection against credential guessing or targeted abuse.

## Decision

Use the existing SQL Server primary database as the shared backing store for distributed identity rate limiting in V1. Redis is not introduced as a new production dependency for this scope. This choice follows the approved V1 hosting architecture, which already requires SQL Server and does not currently approve a separate distributed-cache service.

Do not treat the current in-memory policy as sufficient for a multi-replica production deployment. Replace it for production with a SQL Server-backed implementation whose counter operations are atomic across API replicas. Keep an in-process limiter only as an explicitly named development/test option; it must not silently become the production fallback.

The SQL implementation must:
- Store only a policy identifier, a keyed digest of the normalized partition key, a UTC window boundary, a bounded counter, and expiry/cleanup metadata. Never persist raw IP addresses, usernames, phone numbers, or email addresses.
- Use a database-enforced unique key over policy, partition digest, and window boundary.
- Increment and enforce permits in one atomic database operation/transaction, using appropriate SQL Server locking/isolation or a stored procedure. A read-then-write sequence without concurrency protection is prohibited.
- Apply bounded command timeouts, indexes for active-window lookups and cleanup, and a retention/cleanup strategy.
- Fail closed for protected identity operations when the shared limiter is unavailable, unless a separately reviewed emergency policy explicitly authorizes degraded operation.
- Keep policy limits and windows configurable and bounded; do not allow untrusted request data to choose policy names or limits.

The SQL-backed limiter is an abuse-control mechanism, not a replacement for account lockout or credential verification. Measure its database load under expected peak authentication traffic before production rollout. If that load is unacceptable, a separately reviewed infrastructure decision may introduce a dedicated distributed store later.

The production policy must combine independent dimensions rather than relying on a single client-controlled identifier:

1. A source-network bucket derived only from a validated client address.
2. An account or normalized-identifier bucket, using a keyed one-way digest so raw usernames, phone numbers, and email addresses are not stored in limiter keys or logs.
3. An endpoint/action bucket to constrain expensive authentication and recovery operations.
4. A bounded global safety limit to protect the service and shared store.

Counter updates and window expiry must be atomic across replicas. Limits, windows, key derivation, and lockout interaction must be configuration-driven, bounded, and observable. Responses must not disclose whether an account exists. Existing generic authentication failures and account-lockout behavior must remain intact.

## Trusted proxy requirements

Forwarded headers must not be enabled with unrestricted trust.

- Configure an explicit allowlist of trusted proxy IPs or networks and, where applicable, a bounded forward limit.
- Accept forwarded client addresses only when the immediate remote peer is a configured trusted proxy.
- Ignore or reject forwarded headers from untrusted peers.
- Ensure the edge proxy removes client-supplied forwarding headers and writes its own canonical values.
- Document the exact production topology and validate it in deployment tests.
- Do not use a forwarded address as an authorization identity; it is only an input to abuse controls and operational diagnostics.

Until this configuration is reviewed and deployed, the application must not claim that its IP partition represents the real end-user address behind a proxy.

## Endpoint coverage

The security test matrix must prove that every relevant endpoint is covered, including:

- Student registration, OTP request, phone verification, sign-in verification, refresh, and logout.
- Teacher OTP request/verification, sign-in, refresh, and logout.
- Administrator password + TOTP sign-in, recovery-code sign-in, refresh, logout, and both MFA replacement operations.

Authentication and recovery responses must remain account-enumeration resistant. A rejected request must not leak whether the identifier maps to an existing, disabled, locked, or otherwise unavailable account.

## Required validation before production

- Two or more API instances share the same effective counters.
- Concurrent requests cannot exceed a configured atomic permit limit due to race conditions.
- Account-key normalization and keyed digesting are deterministic and do not persist raw identifiers.
- A client cannot spoof its source address with arbitrary forwarding headers.
- A request from a configured trusted proxy uses only the validated forwarded chain.
- A request from an untrusted peer cannot influence the effective client address.
- Shared-store timeout/unavailability follows the reviewed fail-closed behavior.
- All endpoint groups listed above are covered by policy-registration tests.
- Limits and rejection metrics are observable without logging passwords, OTPs, recovery codes, refresh tokens, or raw account identifiers.
- Existing unit and SQL Server integration suites remain green.

## Rollout

The current in-memory policy may remain for local development and single-instance test environments, but deployment documentation must explicitly identify its limitations. Production multi-replica deployment is gated on the distributed limiter, trusted-proxy configuration, endpoint-coverage tests, and operational monitoring described above.

## V1 implementation choice

SQL Server is the accepted shared store for V1. The schema and implementation must be load-tested with concurrent requests from multiple API instances before production enablement. A future move to Redis or another shared store requires a separate architecture decision and operational ownership; it is not assumed by this ADR.

## Implementation contract

The first implementation will enforce the limiter through ASP.NET Core endpoint filters, not a middleware that reparses request bodies. Minimal API filters run after request binding and can inspect the already-bound request record, route metadata, and authenticated claims. This avoids a second JSON parser, body buffering, and a separate set of payload-size and encoding edge cases.

- Each protected endpoint must attach an explicit, code-owned rate-limit descriptor. The descriptor selects the fixed policy/action identifier and a typed identifier extractor; request data must never select a policy or its limits.
- Student and teacher sign-in/OTP operations derive the identifier bucket from the endpoint's canonical phone-number input. Authenticated student phone-change operations derive it from the authenticated student subject, not the user-selected destination number, so changing target numbers cannot bypass the per-account limit. Administrator sign-in and recovery derive it from the canonical username input. Canonicalization rules must match the identity domain's actual lookup semantics; do not introduce case-folding or phone rewriting without verifying those semantics.
- Refresh and logout operations derive a credential-scoped bucket from the supplied refresh token. MFA replacement operations derive the account bucket from the authenticated administrator subject claim. These values are HMACed immediately and must never be logged or persisted in raw form.
- Every request evaluates its applicable source-network, identifier/credential, action, and global buckets as one logical decision. The SQL operation must commit all applicable increments together only when all buckets have capacity; a rejection must not partially consume unrelated buckets. A stored procedure or equivalent single-transaction command must lock/update bucket keys in deterministic order to limit deadlocks.
- The endpoint filter executes before the endpoint handler. If the SQL limiter, its HMAC key, or a required validated client address is unavailable, it returns a generic service-unavailable response and does not invoke the identity handler. There is no implicit in-memory fallback in production.
- The initial in-memory limiter may be retained only behind an explicit development/test configuration switch. Production startup must reject that mode when the environment is Production.
- Trusted forwarded headers are processed before routing and filtering, with only configured KnownProxies/KnownNetworks and a bounded forward limit. An empty or invalid trust configuration must not silently trust all proxies.

The initial SQL schema should use a bounded policy/action key, fixed-size digest, UTC window start, bounded counter, and expiry timestamp. The unique key is policy/action + digest + window start. Cleanup must be bounded and must not contend with active-window writes. HMAC key material is supplied through deployment secret configuration, is separate from authentication signing and TOTP-protection keys, and supports a documented rotation procedure.

## Implementation sequence and release gates

1. Add the SQL schema, migration, atomic multi-bucket operation, and infrastructure service; verify the model and migration against SQL Server.
2. Add the endpoint-filter contract and typed descriptors for every endpoint in the coverage list. Remove the production in-memory policy only after the SQL service is registered and its configuration is validated.
3. Add trusted-proxy configuration before enabling forwarded headers; test trusted and untrusted peers independently.
4. Add integration tests for shared counters across independently-created service/API instances, concurrent limit enforcement, all-or-nothing bucket increments, database outage, missing HMAC key, malformed/missing identifiers, endpoint coverage, and absence of raw PII/secrets in persisted data and logs.
5. Load-test SQL Server at expected peak identity traffic and document thresholds, cleanup behavior, monitoring, and deployment configuration.

The anonymous administrator recovery-result endpoint remains disabled until these gates pass. This ADR does not authorize enabling it early.
