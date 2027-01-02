# Student Identity & Session Acceptance Criteria

Status: engineering decomposition of the approved AUTH-000001 and DEV-000001 baseline. Scope: API identity registration, phone verification, sign-in, refresh rotation, logout and session controls. These criteria describe intended behavior; provider-backed OTP delivery and end-to-end device validation remain integration work.

## Registration and phone verification
- **AUTH-AC-001**: Registration accepts an Iranian mobile number in E.164 format (+989xxxxxxxxx); invalid values receive HTTP 400.
- **AUTH-AC-002**: Registration for an already registered phone is not treated as success; API responds HTTP 409 with a generic message.
- **AUTH-AC-003**: Valid registration returns HTTP 202 with account identifier and status.
- **AUTH-AC-004**: Phone verification activates an eligible account only after successful OTP verification; invalid code/account receives HTTP 400.
- **AUTH-AC-005**: OTP throttling is enforced; throttled requests return HTTP 429.
- **AUTH-AC-006**: Identity endpoints fail closed with HTTP 503 when required identity, delivery, or signing dependencies are not configured.
- **AUTH-AC-007**: A production SMS provider must be selected and integrated for OTP delivery; provider credentials are supplied through deployment secrets, never committed to source control.
- **AUTH-AC-008**: SMS integration is verified in staging for successful delivery, provider rejection, timeout, retry/idempotency behavior, rate limits, and safe logging. Production OTP remains fail-closed until these checks pass.

## Sign-in and access tokens
- **AUTH-AC-009**: Sign-in code requests return a generic response that does not reveal account eligibility.
- **AUTH-AC-010**: Successful OTP sign-in issues a session, opaque refresh token, signed access token, and explicit expiry timestamps.
- **AUTH-AC-011**: Invalid OTP or ineligible account does not issue tokens and returns HTTP 401.
- **AUTH-AC-012**: Access tokens bind identity to account and session; signing configuration must be present.

## Session lifecycle and device limit
- **DEV-AC-001**: An account may have at most two active sessions/devices; creation beyond the limit is rejected.
- **DEV-AC-002**: Session inactivity and refresh-token expiration are checked before use.
- **DEV-AC-003**: Refresh tokens are stored as hashes, not raw tokens.
- **DEV-AC-004**: Successful refresh rotates the token; consumed token is recorded in replay history.
- **DEV-AC-005**: Reuse of a consumed refresh token revokes its token family and emits a security audit event.
- **DEV-AC-006**: Concurrent refresh race does not produce multiple successful rotations; losing requests are rejected.
- **DEV-AC-007**: Token families are scoped per session/device, so replay revocation does not implicitly revoke unrelated device sessions.
- **DEV-AC-008**: Logout revokes corresponding active session and returns HTTP 204; invalid/inactive refresh token returns HTTP 401.
- **DEV-AC-009**: Every request authenticated with a student access token verifies the account is active and the bound server-side session is not revoked, expired, or inactive; a revoked session or missing/inactive account is rejected before the endpoint handler runs. Course payment initiation is included in this central validation.
- **DEV-AC-010**: Phone-number change revokes all active sessions in the same database transaction as the phone update; subsequent requests using access tokens bound to those sessions are rejected immediately by central JWT validation.

## Account deletion
- **ACC-DEL-001**: Account deletion requires authenticated, purpose-specific OTP confirmation.
- **ACC-DEL-002**: Account transition, OTP consumption, session revocation, and audit append are atomic.
- **ACC-DEL-003**: Deletion blocks sign-in, refresh, existing access tokens, purchases, and protected course operations centrally.
- **ACC-DEL-004**: Course purchase/payment ledger rows are preserved according to an approved retention policy; no cascade deletion is permitted.
- **ACC-DEL-005**: Offline license renewal after deletion returns terminal revocation; Android removes local decryption keys and blocks playback.
- **ACC-DEL-006**: Retention/anonymization policy and phone-number reuse policy are approved before personal-data purge is enabled. See [account deletion contract](../security/student-account-deletion-contract.md).

## Audit and verification
- **SEC-AC-001**: Session creation, successful refresh, logout, replay detection, and relevant race outcomes are audit-recorded.
- **SEC-AC-002**: Audit records must not contain raw OTPs, access tokens, or refresh tokens.
- **QA-AC-001**: Backend CI builds solution and runs automated identity/session tests on each change.
- **QA-AC-002**: Before production readiness, verify OTP delivery with real provider, SQL Server persistence, rate-limit behavior, and two-device flows in staging.


## Phone-number change protection
- **AUTH-AC-013**: A phone-change request creates a pending security operation; it does not immediately alter the account phone number.
- **AUTH-AC-014**: The application persists and presents an in-app security notification to the account's existing authenticated app sessions before the phone change can be completed. The notification identifies the request time and device context, masks the proposed new number, and explains how to reject an unrecognized request. It must not expose OTP values or full phone numbers.
- **AUTH-AC-015**: A phone change requires successful, purpose-bound OTP verification sent independently to both the currently registered phone number and the proposed new phone number. Possession of the new number alone is never sufficient.
- **AUTH-AC-016**: A rejection of the pending request invalidates its outstanding OTP challenges and prevents confirmation. Pending requests expire and are rate-limited; only one active phone-change request per account is allowed.
- **AUTH-AC-017**: The pending request is bound to the authenticated account, current phone, proposed phone, and initiating session/device context. A stale request cannot be confirmed after another phone change, account suspension, or account deletion.
- **AUTH-AC-018**: Phone update, consumption of both OTP challenges, revocation of all active sessions, and security audit append remain one atomic SQL transaction. Any persistence failure rolls back the entire operation.
- **AUTH-AC-019**: After successful change, the application sends a security notification to the account's newly registered phone/account channel and requires sign-in again. Notification delivery failure must not silently report an uncompleted change as successful.

## Privacy-preserving account recovery
- **AUTH-AC-020**: The platform does not collect or use students' legal names, national identifiers, identity-document images, dates of birth, or other identity attributes to prove account ownership.
- **AUTH-AC-021**: If the student has lost access to the currently registered phone, recovery is a separate, controlled process; the ordinary phone-change endpoint must never bypass current-phone OTP verification.
- **AUTH-AC-022**: Exceptional recovery may proceed only when an authorized reviewer verifies sufficient pre-existing technical and/or financial evidence already held by the platform (for example, a payment record matched against the platform's own ledger), and a separate administrator approves the action. A claimant-supplied transaction reference alone is not proof until matched to authoritative records.
- **AUTH-AC-023**: Recovery evidence must be minimized, access-controlled, retained only under an approved retention schedule, and fully audit-recorded. Support staff cannot directly change the account phone or approve their own request.
- **AUTH-AC-024**: Recovery preserves the immutable student account identifier, course entitlements, purchases, learning progress, exam results, and teacher interactions. All active sessions and refresh-token families are revoked after approved recovery; pending phone-change/recovery challenges are invalidated.
- **AUTH-AC-025**: If authoritative evidence is absent, insufficient, inconsistent, or cannot be independently verified, recovery is denied. A new phone number or possession of it alone cannot establish ownership.
- **AUTH-AC-026**: Recovery requests are rate-limited, duplicate/concurrent requests are controlled, and security notifications are sent through available previously verified account channels without disclosing secrets.

## Atomic student phone verification
- **AUTH-AC-027**: Verification of a pending student account must consume the purpose-bound signup OTP, activate the account, and append the security audit event in one SQL transaction.
- **AUTH-AC-028**: If account activation or audit persistence fails, OTP consumption and activation must roll back together. Invalid OTP attempts must still commit their attempt counters while leaving the account pending.
- **AUTH-AC-029**: Concurrent verification attempts may activate an account only once; an already-active, deleted, or missing account cannot consume an OTP through the verification endpoint.

## OTP abuse and SMS cost controls
- **AUTH-AC-030**: Every endpoint that can initiate student or teacher OTP delivery must apply the shared SQL-backed network, identifier, action, and global rate limits before executing the delivery workflow.
- **AUTH-AC-031**: OTP issuance must enforce a 60-second per-phone cooldown, no more than 5 issuance attempts per destination phone per rolling fixed hour window, and no more than 10 per destination phone per UTC day. The existing OTP challenge cooldown remains the minute-level enforcement.
- **AUTH-AC-032**: OTP issuance must enforce a per-account UTC-day quota of 10 operations, including phone-change requests, so changing destination numbers cannot bypass the account-level limit.
- **AUTH-AC-033**: A configurable global UTC-day ceiling of 500 OTP issuance operations must be enforced across all API instances. Because a phone-change operation can send two messages, the ceiling bounds the maximum daily OTP SMS volume to 1,000 messages.
- **AUTH-AC-034**: All quota dimensions for one request must be consumed atomically in SQL Server. Rejection in any bucket must roll back increments in every other bucket; counters must be shared across API instances and partition keys must be stored only as HMAC digests.
- **AUTH-AC-035**: Missing/invalid rate-limit configuration, missing source address, or rate-limit database failure must fail closed with no OTP delivery. Exceeded quotas return HTTP 429; provider outages and quota-store outages must not silently fall back to unthrottled delivery.
- **AUTH-AC-036**: Quota windows and defaults must be deployment-configurable within validated bounds, observable through aggregate metrics without logging phone numbers, OTP values, raw partition keys, or other personal identifiers.

## Atomic student sign-in and session creation
- **AUTH-AC-037**: For student sign-in, account/phone validity, active-device limit evaluation, purpose-bound single-use OTP verification, session persistence, and the `session.created` audit event must be coordinated in one SQL Server transaction. If the account is inactive, the registered phone changed, or the two-device limit is reached, the OTP must remain unconsumed. Invalid-code attempt counters must commit without creating a session. If session or audit persistence fails after a valid OTP, the transaction must roll back OTP consumption and all session/audit writes. Concurrent sign-ins must never exceed two active sessions.


## Exceptional account-recovery evidence retention
- **AUTH-AC-038**: Every exceptional recovery case has a durable case identifier, immutable final-decision/closure timestamp, outcome, reviewer identity, approver identity, and references to the minimum technical/financial evidence actually relied upon. Do not copy unnecessary source records into the case.
- **AUTH-AC-039**: Evidence review and approval are performed by distinct authorized identities. The reviewer cannot approve their own recommendation; every view, export, decision, and administrative action is access-audited.
- **AUTH-AC-040**: Retain the relevant existing technical and financial evidence, its minimum necessary references, and the decision record for five years from the final decision/closure timestamp. The clock must not be reset by later reads, exports, or unrelated account activity.
- **AUTH-AC-041**: Retained evidence is protected by least-privilege access and encryption in transit and at rest. Evidence access and export records must identify the actor, case, action, and timestamp without duplicating secrets or unnecessary personal data.
- **AUTH-AC-042**: A legal hold may suspend scheduled deletion only when supported by a documented, authorized basis and a recorded scope. Removing a hold must restore the original retention deadline rather than starting a new five-year period.
- **AUTH-AC-043**: At the five-year deadline, evidence is securely deleted or irreversibly anonymized unless a valid documented legal hold applies. The deletion process is idempotent, retryable, monitored, and produces an audit record that does not retain the deleted evidence itself.
- **AUTH-AC-044**: Automated tests cover retention-boundary behavior, legal holds, hold release, failed/retried deletion, access authorization, access/export auditing, and prevention of premature deletion. Exceptional recovery remains disabled and fail-closed until these controls and SQL Server integration tests pass.
