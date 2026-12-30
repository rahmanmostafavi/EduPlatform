# Student Account Deletion and Data-Retention Contract

Status: design contract / implementation not yet complete. This document records the required behavior before adding destructive account-lifecycle code. It does not claim that deletion endpoints, offline licenses, or client flows currently exist.

## Goals

- Give a student a clear, authenticated account-deletion path.
- Immediately prevent further authenticated use after deletion is committed.
- Revoke all active student sessions and refresh-token families.
- Ensure an offline copy cannot continue to be used indefinitely after the device reconnects and learns that the account was deleted.
- Preserve purchase/payment evidence and referential integrity until applicable retention rules permit disposal.
- Keep security audit evidence append-only and free of phone numbers, OTPs, or raw credentials.

## Existing persistence constraints

- `StudentAccount` currently has PendingVerification, Active, and Suspended states; there is no deletion state or deletion timestamp.
- `CoursePurchases.StudentAccountId` has a restrictive foreign key to `StudentAccounts`. Purchase snapshots include course/price/payment references and must not be cascade-deleted with the account.
- Student session and refresh-token records are persisted separately. Existing access-token validation checks account/session usability centrally.
- The current repository tree does not contain a device/offline-license persistence model or an offline-license validation endpoint. The exact license schema and client key-erasure flow are therefore not yet implemented or verified.

## Required lifecycle

1. **Request**: An authenticated student starts deletion. Require recent proof of control of the registered phone using a purpose-specific, short-lived, single-use OTP. Do not reuse sign-in or phone-change challenges across purposes.
2. **Explain before confirmation**: State that account access will stop, all sessions will be revoked, and offline downloads will become unusable after the device reconnects and receives the revocation result. Explain which purchase/payment records must be retained and for how long once the applicable retention policy is approved.
3. **Confirm atomically**: In one SQL Server transaction, verify the account is still eligible and the deletion challenge is valid; transition the account to a non-authenticatable deletion state; revoke every active session; invalidate all refresh-token families; append a security audit event. Any persistence failure must roll back the entire state transition and challenge consumption.
4. **Enforce centrally**: JWT/session authorization, refresh, sign-in, purchase, payment, course entitlement, teacher Q&A, and all other student-protected operations must reject a deleted/deletion-pending account. Do not rely only on client-side logout.
5. **Offline revocation**: On every online license renewal or protected-content authorization, check account state and entitlement server-side. A deleted account must receive a terminal revocation result. The Android client must stop playback, delete cached decryption keys/license material, and mark downloaded content unusable. Do not claim that already-downloaded ciphertext can be remotely erased while the device is offline.
6. **Retention and anonymization**: Keep purchase/payment ledger rows and required audit evidence independent of the student login identity. Before implementation, define a retention schedule with legal/accounting review. After that period, anonymize or delete personal identifiers only where permitted; never delete a purchase row merely to satisfy account deletion.
7. **Idempotency and support**: Repeated confirmation requests must not reactivate the account or produce duplicate side effects. Provide a documented support recovery path for mistaken requests only if policy permits; it must not bypass identity proof or restore revoked sessions.

## Data and API design constraints

- Prefer an explicit lifecycle state and timestamps (for example, deletion requested/confirmed timestamps) over hard deletion of the account row.
- The final state must be non-authenticatable and must not be represented as ordinary suspension.
- Preserve the stable account ID for purchase, payment, teacher-revenue, and audit references until retention rules permit anonymization.
- Do not recycle the old phone number into another account until the approved retention and abuse-prevention policy allows it. A phone-number tombstone or keyed lookup digest may be required; its retention and key rotation must be specified.
- Do not expose whether a phone number or account exists through deletion request/OTP responses.
- Add rate limits, purpose separation, audit events, and SQL Server concurrency tests.
- A deletion transaction must not call an external SMS provider or media service while holding a database transaction. Issue the OTP before confirmation; use an outbox for any post-commit external notification if one is required.

## Acceptance criteria

- Deletion requires an authenticated student session and successful purpose-specific OTP confirmation.
- Invalid, expired, reused, or wrong-purpose OTP does not delete the account.
- Concurrent confirmation attempts result in one committed deletion.
- Failure to revoke sessions or write the audit event rolls back deletion and OTP consumption.
- Existing purchase and payment records remain queryable for authorized accounting/admin workflows after deletion.
- Deleted accounts cannot sign in, refresh, use an existing access token, buy courses, or access protected course services.
- Device license renewal after deletion returns a terminal revocation; Android removes local decryption keys and blocks playback.
- Offline playback before the device reconnects is explicitly documented as an unavoidable connectivity limitation.
- Retention/anonymization policy is approved and tested before any personal-data purge is enabled.
- All lifecycle and SQL Server transaction tests run in CI against SQL Server, not only in-memory substitutes.

## Decisions still required

- Applicable legal/accounting retention duration and exact data fields to retain.
- Whether deletion has an immediate final state or a reversible grace period.
- Phone-number reuse/tombstone duration.
- Exact offline-license format, device binding, key storage, revocation response, and Android key-erasure behavior.
- Whether deletion confirmation is OTP-only or requires an additional recent-authentication step.
- Support recovery policy after confirmation.
