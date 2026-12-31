# Production startup readiness gate

The API deliberately refuses to start in the Production environment until its identity infrastructure has the required production configuration and a real OTP delivery provider is registered.

## Configuration checked at startup

- `ConnectionStrings:EduPlatform` must be present.
- `Authentication:SigningKey` must contain at least 32 UTF-8 bytes.
- `Authentication:Issuer` and `Authentication:Audience` must be present.
- `Identity:Otp:HmacKey` must be base64-encoded and contain at least 32 random bytes.
- `IdentityRateLimiting:HmacKey` must be base64-encoded and contain at least 32 random bytes. If `IdentityRateLimiting:PreviousHmacKey` is supplied during rotation, it must also be valid and differ from the current key.
- `AdminSecurity:TotpEncryptionKey` must be base64-encoded and decode to exactly 32 bytes.
- `AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId` and its matching `Keys:<key-id>` entry must identify an available 32-byte AES-256 key.
- `StudentSecurity:RefreshRecovery:ActiveKeyId` and its matching `Keys:<key-id>` entry must identify an available 32-byte AES-256 key.
- Every configured key-ring entry must have a valid key identifier and decode to exactly 32 bytes.

All secrets must be supplied by the deployment secret manager or equivalent protected configuration. They must not be committed to source control, placed in checked-in appsettings files, logged, or sent through chat. Staging and production must use independent keys.

## Current implementation boundary

The SQL-backed OTP challenge service is implemented and selected when the OTP HMAC key is supplied to infrastructure registration. Without that key, infrastructure falls back to the in-memory OTP service, which is development-only and unsuitable for multiple API instances.

The SQL-backed OTP service uses serializable transactions and SQL Server locking for cross-instance cooldown and single-use verification. Phone-change verification is coordinated in the same transaction as the account update, session revocation, and security audit write.

The production delivery boundary is still incomplete:

- The registered default delivery adapter is `UnconfiguredOneTimePasswordDelivery`.
- No real SMS provider has been selected, configured, or registered.
- End-to-end SMS delivery, provider failure handling, delivery monitoring, and production rate/abuse validation remain outstanding.

The readiness guard therefore continues to block Production startup unconditionally after validating the required configuration. A configuration flag must not bypass this gate.

## Required release evidence

Before removing the gate, complete and retain evidence for:

1. A selected SMS provider and a production adapter with secrets supplied outside source control.
2. Successful staging delivery and verification for student registration, sign-in, teacher flows, and both sides of phone-number change.
3. Provider timeout, rejection, retry, cooldown, expiry, attempt-lockout, and delivery-failure tests.
4. SQL Server integration tests using `EDUPLATFORM_SQLSERVER_TEST_CONNECTION`, including concurrent requests across service instances.
5. Monitoring and alerting for provider availability, delivery failures, OTP abuse, and queue/backlog behavior.
6. Deployment-specific verification of trusted-proxy topology, key rotation, and production load behavior.

Development and test environments retain their existing startup behavior. This document does not claim that the unconfigured delivery adapter can send messages or that in-memory OTP storage is production-safe.
