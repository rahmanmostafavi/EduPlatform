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

## 4. Controls, audit, and evidence retention

- Enforce rate limits, expiry, duplicate-request protection, and concurrency control for both normal changes and exceptional recovery.
- Store OTP verifiers as keyed digests; never persist or log plaintext OTPs.
- Record request, reviewer decision, administrator approval, evidence categories/reference IDs, cancellation, denial, and completion in tamper-resistant security audit records. Avoid copying unnecessary payment or personal data into audit payloads.
- Retain the technical and financial evidence actually relied upon for an exceptional account-recovery decision for **five years after the final decision/closure of that recovery case**. The retention applies only to existing, relevant platform evidence and its minimum necessary references/decision record; it does not authorize collecting student identity documents or legal identity details.
- Restrict retained evidence to least-privilege support/security roles, encrypt it at rest and in transit, log every access/export, and prevent alteration or silent deletion during the retention period. At the end of five years, securely delete or irreversibly anonymize the retained recovery evidence unless a documented legal hold requires continued preservation.
- The five-year period is a product retention decision, not a statement that a particular jurisdiction legally requires five years. Applicable legal obligations and privacy requirements must be checked before production deployment.
- A support operator must not approve their own request; approval must be attributable to a distinct administrator identity.
- Never expose a recovery route that accepts only a new phone number, a user-provided transaction reference, or a support-agent assertion.

## 5. Implementation status

The normal phone-change flow now has a persisted, ten-minute pending request bound to the student account and initiating active session. Each request receives a unique OTP purpose, and both phone challenges are issued under that purpose. The API supports account-level pending-request lookup for other authenticated sessions, returns the proposed phone masked with device context, and supports cancellation. Cancellation invalidates both request-scoped OTP challenges. Expired requests are transitioned when accessed or when a new request conflicts with the same account or destination phone.

Confirmation uses one SQL transaction for OTP pair verification/consumption, account phone update, pending-request completion, revocation of all active student sessions, and the security audit event. Failed OTP attempts are committed without changing the account or completing the request. A new request cannot be created from an inactive or unrelated session, and overlapping pending requests are protected by serializable transactions and filtered unique indexes.

The account-level pending-request endpoint is a server-side notification feed, not a completed mobile notification experience. The mobile UI, persistent notification read/delivery state, push/SMS notification delivery, and operational monitoring remain unimplemented. The exceptional account-recovery workflow (when the old phone is unavailable) is also not implemented. The five-year evidence-retention controls are now implemented in the persistence layer: encrypted evidence envelopes, append-only evidence-access audit records, legal-hold state and immutable hold history, serialized legal-hold/cleanup transitions, and a scheduled cleanup worker that cryptographically erases evidence in bounded batches. SQL Server integration tests cover due and held cases, retention deadlines, audit persistence/rollback, batch limits, and legal-hold races; Backend, SQL Server Integration, and Flutter CI passed for commit `a71894d311a9785a57029e3db9fe69c02120957b`. These storage and retention controls do not mean the exceptional recovery workflow itself is implemented.

Before this contract can be claimed as fully implemented, implement the exceptional recovery workflow end to end: request creation and expiry, verified new-phone challenge, extraction and independent verification of existing technical/financial evidence, reviewer recommendation, separate administrator approval, atomic phone binding, pending-challenge invalidation, session/refresh-family revocation, and complete audit persistence. Add SQL Server concurrency/rollback tests and API authorization tests for every transition. Implement the mobile notification experience only after the required UI design discussion and approval. Production notification delivery/monitoring and operational review procedures remain required. The exceptional recovery workflow must remain disabled until these workflow controls and tests are complete.

The exceptional recovery workflow is not available yet, despite the now-implemented evidence-retention foundation. The mobile in-app warning experience is also incomplete. The normal dual-OTP phone-change flow must remain fail-closed and must not be weakened.
