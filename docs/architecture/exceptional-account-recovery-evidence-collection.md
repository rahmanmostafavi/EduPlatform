# Exceptional account recovery: authoritative evidence collection design

Status: design derived from the current domain model and SQL persistence implementation. No recovery endpoint or UI is enabled by this document.

## Security boundary

Evidence collection must be read-only with respect to student, purchase, payment, session, entitlement, and security-audit source records. The account scope is taken from the persisted `ExceptionalRecoveryCase.StudentAccountId`; callers must not supply or override it. A claimant-provided transaction reference is only a lookup hint and never proof.

The collector must run only after an active administrator session and a dedicated evidence-collection permission have been checked against current database-backed authorization. The exact permission code must be added to the permission catalog and tested before implementation is exposed. Evidence collection and evidence viewing must be audited; failure to persist the access audit must fail closed.

No national ID, student name, identity document, OTP, raw access/refresh token, token hash, token family ID, password, MFA secret, recovery code, or arbitrary callback payload may be collected or serialized.

## Authoritative source mapping

### Payment ledger evidence

Use the persisted records joined by purchase ID:

1. `commerce.CoursePurchases`: require `StudentAccountId` equal to the case account and `Status = Paid`. Capture purchase ID, course ID/version ID, creation/completion timestamps, currency code, list price, discount, amount due, provider code, provider transaction reference, gateway fee, and frozen teacher revenue-share basis points. Amounts are integer Toman values; `CurrencyCode=IRR` remains the ISO currency code.
2. `commerce.PaymentAttempts`: require a row whose `CoursePurchaseId` matches and whose status is `Succeeded`. Capture attempt ID, provider code, provider payment reference, status, created/initiated/succeeded timestamps, and inquiry count/outcome metadata only where useful. The provider reference must equal the purchase's verified transaction reference. Do not capture idempotency keys, redirect URLs, callback data, or error text.
3. `commerce.CourseRevenueLedgerTransactions` and lines: when the purchase has a revenue-share snapshot, require exactly one matching transaction and validate source reference, currency, gross amount, gateway fee, net amount, and balanced debit/credit lines against the paid purchase. A missing or conflicting ledger allocation is an inconsistency, not evidence to silently ignore.

The trusted payment confirmation path calls the provider verification API and atomically updates the purchase, successful payment attempt, revenue allocation, and entitlement. The recovery collector must not replay callbacks or treat callback payloads as source evidence. Zero-priced `CompletedWithoutPayment` purchases do not establish payment evidence.

### Purchase evidence

Use the same account-scoped `CoursePurchases` rows, including non-paid states only as contextual history. Do not infer ownership from an open/pending purchase. A course entitlement may be checked as a consistency signal, but it must not replace the purchase/payment verification chain for a payment claim.

### Session history evidence

Use `identity.StudentSessions` filtered by the case account. Capture only session ID, created time, last activity time, refresh-token expiry, revoked time, and a coarse presence flag for a device label if necessary. Do not include the device label itself unless a separately approved privacy review establishes a need.

Consumed refresh-token rows are not evidence payloads: their token hashes and recovery ciphertext are security secrets and must never be exported into the recovery snapshot. Token-family IDs and refresh-request IDs are also excluded.

### Security-event evidence

Use `identity.SecurityAuditEvents` filtered by `AccountId = case.StudentAccountId`. Capture only event ID, timestamp, event type, outcome, and bounded source category. Exclude arbitrary reason text and all administrator-specific fields. Include `SessionId` only if the session ID is already part of the same case's session evidence set.

## Consistency and integrity

- Query source records with no-tracking semantics and a consistent database snapshot/transaction. Do not write to source tables.
- Build a versioned, deterministic, minimal snapshot from explicit allow-listed fields; never serialize whole EF entities.
- Verify all cross-record joins and invariants before creating evidence. Any mismatch, missing required corroboration, unsupported legacy state, or query failure returns an inconclusive result and does not create an approval recommendation.
- Compute SHA-256 over the canonical plaintext snapshot, then protect the snapshot with `IExceptionalRecoveryEvidenceProtector`. Store source type, source record ID, capture time, digest, ciphertext, nonce, authentication tag, and key ID.
- The protector's authenticated associated data binds the envelope to case ID, evidence category, source type, source record ID, and capture timestamp. It does not prove that the underlying database source is authentic; source validation is the collector's responsibility.
- Collection must be idempotent for a case/source record/version so retries cannot create duplicate evidence. Conflicting snapshots for the same source record must be flagged for review, not overwritten.
- Retention remains five years from final case closure. Legal hold suspends deletion; releasing a hold restores the original retention deadline.

## Required implementation sequence

1. Add explicit read-only source query contracts and SQL Server repository queries scoped only by persisted student account ID.
2. Add a collector that validates payment/purchase/ledger consistency, builds allow-listed canonical snapshots, hashes and encrypts them, and persists evidence with provenance.
3. Add transactionally consistent case/evidence persistence and append-only access auditing.
4. Add current-session admin authorization with a dedicated permission, and tests proving inactive sessions, missing permissions, cross-account IDs, and audit-store failures fail closed.
5. Add SQL Server integration tests for cross-record consistency, duplicate/retry behavior, concurrent collection, source-record mutation, and no source-table writes.
6. Keep reviewer/approver independence and the final recovery mutation in a separate atomic workflow. Until that workflow is implemented and tested, exceptional recovery remains disabled.

## Known limitations in the current schema

- `PaymentAttempt` stores provider reference and reconciliation summaries, not the full provider verification response. The collector can rely on the successful state only because the existing confirmation service verifies the provider and commits payment state atomically. It must not claim to independently re-verify the provider transaction.
- `StudentSession` stores current session lifecycle state, not a complete per-refresh activity timeline. The evidence must be described as session lifecycle history, not a complete device activity log.
- `SecurityAuditEvent.Source` and `Reason` are free-form bounded strings. Only the allow-listed event type/outcome and normalized source category may be collected; arbitrary text is excluded.
- The current recovery storage entities and encryption primitive exist, but there is no implemented authoritative evidence collector, persistence repository, collection authorization boundary, or end-to-end recovery workflow. No API/UI route may be added until those controls are complete.
