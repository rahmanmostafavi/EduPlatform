# Student Account Recovery Case Storage and Evidence Retention

Status: implementation design derived from the approved privacy-preserving recovery policy and AUTH-AC-038..044. This document does not enable exceptional recovery.

## Security boundary

- Exceptional recovery remains unavailable until the complete workflow, retention controls, authorization, notifications, and SQL Server tests are implemented.
- Never collect national identifiers, identity documents, legal names, dates of birth, or other student identity attributes for recovery.
- The immutable student account ID is the account link. The proposed replacement phone is the only new contact value required by the workflow.
- A claimant-provided transaction reference is a search hint only. Approval requires independently verified evidence already held by EduPlatform.

## Persistence model

Use separate case, evidence, and access-audit records. Do not place evidence payloads or phone numbers in general-purpose security audit text.

### Recovery case

Persist:
- opaque case ID and immutable student account ID;
- proposed phone number in normalized E.164 form, protected as personal data;
- lifecycle state (submitted, under review, rejected, approved, completed, closed);
- creation, review, final-decision, completion, and closure timestamps;
- reviewer admin ID and decision; approver admin ID and decision;
- normalized decision reason code and a bounded operator note that is validated against secrets/identity data;
- retention deadline computed once from final decision/closure time plus five calendar years;
- legal-hold state, documented authority/reference, actor, timestamp, and release metadata;
- concurrency token and idempotency/correlation identifiers.

Reviewer and approver must be distinct active administrators with separately authorized permissions. No self-approval. A case must not become completed until the phone update, OTP consumption for the proposed number, session/refresh-family revocation, pending challenge invalidation, and audit append commit atomically.

### Evidence record

Each item must identify:
- case ID;
- constrained evidence category (for example, platform payment ledger, purchase record, session history, or security event);
- authoritative source type and source record ID;
- capture timestamp and source timestamp where available;
- cryptographic digest of the exact captured evidence representation;
- encrypted minimal evidence snapshot, with authenticated-encryption nonce, tag, and key ID;
- evidence verifier/admin ID and verification outcome;
- retention deadline inherited from the case.

A reference and digest alone do not preserve evidence if the source record can later change or be deleted. Therefore, retain a minimal encrypted snapshot of only the fields actually relied upon, plus its authoritative source reference. Do not duplicate full payment records or unrelated student data. Do not store raw OTPs, access tokens, refresh tokens, passwords, or identity documents.

Encryption keys must be managed outside the database through a production key-management facility, versioned by key ID, and covered by a documented rotation/recovery procedure. Loss of a decryption key must not silently convert a case into an approved recovery.

The evidence protector uses AES-256-GCM with a 12-byte random nonce and 16-byte authentication tag. Associated data binds the encrypted snapshot to the case ID, evidence category, authoritative source type and record ID, and capture timestamp. Configure `StudentSecurity:ExceptionalRecoveryEvidence:ActiveKeyId` and `StudentSecurity:ExceptionalRecoveryEvidence:Keys:{keyId}` with a base64-encoded 32-byte key. Keep retired keys available for decryption until every snapshot encrypted with them has passed its retention period and been erased. This protector is a storage primitive only; it does not independently establish that a source record is authentic or authorize recovery.

### Evidence access audit

Every evidence view, verification, export, hold change, decision, and deletion must append an immutable audit record containing actor, case/evidence IDs, action, timestamp, outcome, and correlation ID. Do not copy evidence contents into audit records. Read/export audit failure must fail closed for the protected operation.

## Retention and legal holds

- Retention begins at the final decision/closure timestamp, not case creation, evidence capture, later access, or export.
- The deadline is five calendar years after that timestamp, calculated in UTC with explicit leap-day handling.
- Legal hold requires an authorized, documented basis, scope, actor, and timestamp. Holds suspend deletion but do not rewrite the original retention deadline.
- Releasing a hold restores the original deadline. If the deadline has already passed, the next cleanup cycle may delete the evidence.
- Cleanup must be idempotent, batched, retryable, observable, and concurrency-safe across multiple API instances.
- Delete encrypted evidence snapshots and unnecessary case personal data at expiry; preserve only a minimal non-identifying deletion/audit receipt where operationally and legally permitted.
- Do not delete evidence while a valid hold exists. Failed deletion must remain visible and retryable; it must never be silently marked complete.

## Transaction and authorization requirements

1. Case submission verifies the proposed phone through a purpose-bound OTP and creates a pending case; it does not modify the account phone.
2. Evidence collection is limited to existing platform records. Every evidence item is verified against its authoritative source.
3. Reviewer recommendation and separate administrator approval are persisted with append-only audit events.
4. On approval, a single SQL transaction rechecks account state and phone uniqueness, consumes the proposed-phone OTP, changes the account phone, revokes all student sessions and refresh-token families, invalidates pending phone-change/recovery challenges, and appends the completion audit event.
5. Any failure rolls back the account change and all related state transitions.
6. Recovery endpoints must use distributed rate limits and generic claimant-facing responses that do not reveal whether a phone/account exists.
7. Notifications must use available previously verified channels and must not disclose secrets or unnecessary account data.

## Required verification before enablement

SQL Server integration tests must cover:
- distinct reviewer/approver enforcement and permission revocation;
- evidence snapshot encryption/decryption, integrity mismatch, key rotation, and unavailable-key failure;
- atomic OTP consumption, phone update, session revocation, challenge invalidation, and audit persistence rollback;
- concurrent approval, duplicate requests, phone uniqueness races, and stale row-version conflicts;
- evidence access/export audit and fail-closed behavior when audit persistence fails;
- exact five-year boundary, leap-day handling, legal-hold creation/release, hold after deadline, idempotent deletion, retry after failure, and multi-worker concurrency;
- proof that cleanup cannot delete evidence before expiry or while a legal hold is active;
- proof that no student legal-identity fields, OTPs, or tokens are persisted in recovery records or logs.

Do not expose or enable exceptional recovery until all required migrations, authorization checks, key-management controls, cleanup workers, monitoring, and tests are complete.
