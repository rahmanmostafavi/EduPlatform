# Student Phone Change and Privacy-Preserving Account Recovery Contract

Status: approved product/security policy; implementation requirements are recorded in [identity authentication acceptance criteria](../requirements/identity-auth-acceptance.md). This document distinguishes the approved policy from implementation status.

## 1. Privacy boundary

EduPlatform does not collect legal identity details from students for account ownership verification. Do not introduce national IDs, identity-document uploads, legal-name checks, dates of birth, or equivalent identity-proofing fields as a recovery prerequisite.

The student account identifier is an internal immutable identifier, not a legal identity claim. Existing platform records may be used only to the extent necessary for account security and subject to access control and retention policy.

## 2. Normal phone-number change

A normal phone change is available only to an authenticated, active account with access to its currently registered phone.

1. The student requests a change from an authenticated app session.
2. The server creates a pending, expiring, rate-limited operation bound to the account, current phone, proposed phone, and initiating session/device context. It does not update the account at this stage.
3. The app persists an in-app security notification for the existing account sessions. The notification shows the request time and device context, masks the proposed number, and provides a clear way to reject a request the student did not initiate. It never displays OTPs or the full proposed number.
4. A purpose-bound OTP is sent to the currently registered phone and another purpose-bound OTP is sent to the proposed phone. Both must be verified successfully. The proposed number must not belong to another account.
5. If the student rejects the request, the pending operation is cancelled and its OTP challenges are invalidated. Expiry, account status changes, a competing phone change, or account deletion also invalidate the pending operation.
6. Confirmation atomically consumes both OTPs, changes the phone, revokes all active sessions, and appends the security audit event in one SQL transaction. Any failure rolls the transaction back.
7. On success, the app requires sign-in again and a security notification is issued through the new account channel. A failure to deliver a post-change notification must be visible operationally and must not cause the API to falsely claim that an uncommitted change succeeded.

Possession of the proposed new phone alone is never proof of ownership of the existing account. The current-phone OTP remains mandatory in the normal flow.

## 3. Exceptional account recovery when the old phone is unavailable

Recovery is a separate workflow. It must not weaken or bypass the normal phone-change endpoint.

1. The student submits a recovery request and verifies possession of the proposed new phone with a purpose-bound OTP.
2. The platform checks only authoritative records it already holds. Potential evidence includes a payment or purchase record matched against the platform's own transaction ledger, established account/session history, and other pre-existing technical records that can be independently verified. A transaction reference typed by the claimant is only a lookup hint, not proof by itself.
3. An authorized support reviewer records the evidence considered and recommends approval or rejection. The reviewer cannot directly change the phone or approve their own recommendation.
4. A separate authorized administrator approves the request after reviewing the evidence and audit trail.
5. If sufficient independent evidence cannot be established, the request is denied. Do not substitute identity-document collection or guesswork.
6. On approved recovery, the new phone is bound to the same immutable student account. All active sessions and refresh-token families are revoked; pending phone-change and recovery challenges are invalidated; and a complete security audit event is committed.
7. Purchases, course entitlements, learning progress, exam results, and teacher interactions remain associated with the same account.
8. Where an existing verified account channel is still available, the platform sends a security notice. The notice must not disclose OTPs, tokens, or unnecessary account data.

## 4. Controls and audit

- Enforce rate limits, expiry, duplicate-request protection, and concurrency control for both normal changes and exceptional recovery.
- Store OTP verifiers as keyed digests; never persist or log plaintext OTPs.
- Record request, reviewer decision, administrator approval, evidence categories/reference IDs, cancellation, denial, and completion in tamper-resistant security audit records. Avoid copying unnecessary payment or personal data into audit payloads.
- Require least-privilege access to recovery records and define an approved retention/deletion schedule before production.
- A support operator must not approve their own request; approval must be attributable to a distinct administrator identity.
- Never expose a recovery route that accepts only a new phone number, a user-provided transaction reference, or a support-agent assertion.

## 5. Implementation status

The existing normal phone-change foundation issues purpose-bound OTPs to both current and proposed numbers and performs OTP consumption, phone update, session revocation, and audit append atomically. If issuance of the second OTP fails, the first (current-phone) challenge is best-effort invalidated. The second challenge is self-invalidated by the SQL OTP service when delivery fails; if issuance was throttled before creating a challenge, it is deliberately left untouched to avoid cancelling another concurrent request's challenge. SQL-backed invalidation erases the digest and marks the owned challenge unusable. Application and SQL Server tests cover partial-delivery cleanup, explicit challenge invalidation, successful atomic change, rollback on audit persistence failure, incorrect-code attempt persistence, and stale concurrent confirmation.

The following work is still required before this contract can be claimed as fully implemented:

- Persisted in-app security notification, including delivery/read state and a reject/cancel action.
- Explicit persisted pending phone-change lifecycle, expiry, user rejection/cancellation, and invalidation of both OTP challenges when rejected or expired.
- The separate recovery request/reviewer/administrator approval workflow and its evidence-verification rules.
- SQL Server concurrency, failure-injection, API authorization, rate-limit, and end-to-end tests for these workflows.
- Production notification delivery/monitoring and operational review procedures.

Until those controls and tests are complete, the exceptional recovery workflow is not available and the in-app warning/cancellation behavior is not implemented. Existing dual-OTP normal phone change must remain fail-closed and must not be weakened.
