# Student and Teacher OTP SQL Storage Contract

## Status

The SQL Server challenge table, domain state model, SQL-backed application service, transaction/locking behavior, and cleanup worker are implemented. SQL Server integration tests have been added and their execution was verified by the successful SQL Server integration job on commit `c03ca648bca53731e22478e024ef9a5f33a05976` (2027-01-02). A production SMS delivery adapter is **not implemented**. Production startup must remain blocked until that adapter and all required CI/integration tests are passing.

## Persistence model

Table: `identity.OtpChallenges`

- `Id`: challenge identifier.
- `PhoneNumberE164`: destination in E.164 format.
- `Purpose`: bounded ASCII purpose identifier; verification must match it exactly.
- `CodeHash`: 32-byte HMAC-SHA-256 digest. Plaintext OTP values must never be persisted or logged.
- `CreatedAt`, `ExpiresAt`, `NextRequestAllowedAt`: UTC challenge and cooldown timestamps.
- `Attempts`: failed verification attempts, constrained to 0..5.
- `Status`: PendingDelivery, Active, Consumed, Failed, or Locked.

The model has indexes for phone/purpose chronology, phone/purpose cooldown lookup, and expiry cleanup. SQL constraints reject invalid status, attempt, and timestamp ranges.

## Implemented service semantics

1. Generate cryptographically random six-digit codes.
2. Compute HMAC-SHA-256 with a dedicated server-side pepper/key from secret configuration or a managed key store. Do not reuse the JWT signing key or database credentials.
3. Insert a PendingDelivery challenge under a serializable transaction and enforce cooldown across all API instances using SQL locking/conditional writes.
4. Send the code through the configured delivery adapter. Only transition the challenge to Active after delivery reports success. If delivery fails or the process crashes before activation, the code must remain unverifiable.
5. Verify only the newest eligible challenge for the exact phone and purpose. Compare hashes in constant time.
6. Increment failed attempts atomically; lock the challenge at five failures.
7. Consume a successful challenge atomically so concurrent verifications cannot both succeed.
8. Verify two phone challenges in one SQL transaction. If either code is wrong, consume neither; increment attempts only for the challenge with the wrong code.
9. Cleanup expired challenges without deleting audit-relevant data prematurely. Never log the OTP or its HMAC key.

## SQL Server integration tests (CI execution verified)

The SQL Server test suite currently covers:
- issue in one service instance and verify in another;
- stored digest is a 32-byte value, not the plaintext OTP;
- two-phone verification leaves both challenges active when one code is wrong, increments only the incorrect challenge, then consumes both on success;
- concurrent verification allows exactly one successful consumption;
- concurrent issuance enforces a single cooldown winner across service instances.

Domain and DI tests additionally cover challenge activation, delivery failure state, expiration, superseded challenge invalidation, five-attempt lockout, purpose separation, and selecting SQL storage only when a valid dedicated HMAC key is configured.

Still required before production: SQL-level concurrent attempt-limit test, delivery failure/crash integration test, cleanup worker integration test, and a documented/tested key-rotation strategy. The full Backend Build & Test, SQL Server Integration, and Flutter CI workflows all passed on commit `c03ca648bca53731e22478e024ef9a5f33a05976`; this verifies the tests that currently exist, not the outstanding coverage listed above.
 
## Key configuration and deployment gate

Set `Identity:Otp:HmacKey` to a base64-encoded, cryptographically random value containing at least 32 bytes. Keep it in a secret manager/environment secret; never commit it, log it, or reuse the JWT signing key. DI selects the SQL-backed service only when this key is configured; otherwise development/test uses the in-memory fallback. The API passes this setting to infrastructure registration. Expired challenge rows are deleted after 24 hours beyond their expiry by a hosted cleanup worker.



Do not register the in-memory implementation as a production service. Do not remove the production startup block until the SQL-backed service, production delivery adapter, key configuration validation, the outstanding SQL Server coverage above, and all required deployment checks are implemented and passing.


### Atomic student phone change

The phone-change flow runs inside one SQL Server serializable transaction. The account repository starts the transaction, verifies that the account still has the expected current phone and that the new phone is unused, then invokes the OTP service using the same scoped DbContext. The SQL OTP service detects the ambient EF transaction and does not commit it independently. On successful verification, both OTP challenges are consumed in the same commit as the phone update, session revocation, and security audit event. If account/session/audit persistence fails, the transaction rolls back and both OTP challenges remain active. If a code is incorrect, the failed-attempt counter is committed while the phone and sessions remain unchanged.
