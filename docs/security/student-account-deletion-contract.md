# Student Account Deletion Implementation Notes

Implemented on the feature branch:
- A distinct Deleted account state and deletion timestamp.
- Authenticated request-code and confirm endpoints under /api/v1/identity/account/deletion.
- Dedicated student-account-deletion OTP purpose, isolated from registration/sign-in/phone change.
- One serializable SQL Server transaction consumes the OTP, marks the account deleted, revokes all active sessions and appends the audit event. Invalid codes persist attempt counters without changing account/session state.
- SQL OTP verification joins an ambient transaction when one exists.
- Confirmation rechecks the account's current phone number inside the transaction, preventing a race with a concurrent phone-number change.
- Deleted accounts cannot be suspended or otherwise moved back into another lifecycle state.
- Application-level tests cover purpose isolation, invalid code handling, and current-phone binding.
- Purchase/payment rows and the account row are preserved; the unique phone index remains, preventing immediate phone-number reuse.

Not yet implemented: Android deletion UI and credential/local-data cleanup; offline-license persistence and renewal/revocation API; Android decryption-key erasure/playback block; approved legal/accounting retention and phone-reuse policy; SQL Server integration tests for transaction rollback/concurrency/retained purchases; successful CI execution.

An offline device cannot receive a revocation while disconnected. Local encrypted media may remain present until reconnection; the client must then receive terminal revocation, erase local decryption material and block playback. Remote erasure of offline ciphertext is not claimed.


## Android client contract (required before release)

### Confirmation flow
1. The student must be authenticated as the same student account that owns the local course entitlements.
2. Display a clear, irreversible warning before requesting the OTP. Explain that the account becomes unusable, course access and active sessions are revoked, and protected offline content will stop playing after the client receives the revocation. Explain that encrypted files may remain on disk while the device is offline.
3. Request the confirmation code using POST /api/v1/identity/account/deletion/request-code. Do not expose whether a phone number or account exists in the user-facing message.
4. Submit the OTP to POST /api/v1/identity/account/deletion/confirm. Treat HTTP 204 as server-confirmed deletion only. A 400 means the code is invalid or deletion is not currently possible; 429 means rate limited; 503 means the service is unavailable. Do not locally mark deletion complete on network errors or non-204 responses.
5. After HTTP 204, immediately clear locally cached access/refresh tokens, account-specific preferences, cached profile and API data, and any locally stored credentials. Remove the account from the signed-in UI and require a fresh sign-in for any other account.

### Protected offline media and keys
- Keep content encryption keys in platform-protected storage; do not store plaintext keys alongside media.
- On successful deletion response, erase all locally held decryption keys, offline licenses, and key-bearing caches; block playback of all protected course media.
- On app startup/resume and before protected playback, reconcile account/license state with the server whenever connectivity is available. A terminal account-deletion/revocation response must trigger key erasure and permanent playback blocking for that account.
- While offline, the app cannot learn about a remote deletion. Do not claim immediate remote revocation or remote ciphertext deletion. Encrypted media may remain on device until cleanup is possible; its decryption material must be removed once revocation is learned.
- Local cleanup must be idempotent and safe to retry after process termination. Persist only a minimal non-secret cleanup marker if needed; never persist OTPs or session tokens in that marker.

### Acceptance criteria for Android integration
- [x] Warning and OTP request/confirmation are available only to an authenticated student account (Android UI + authenticated API client).
- [ ] Server HTTP 204 causes token, account cache, offline license, and decryption-key cleanup.
- [x] Invalid OTP, rate limit, timeout, and server errors do not falsely report deletion success (API client/UI handling; automated tests added).
- [ ] Protected playback is blocked after terminal revocation; no cached key can restore it.
- [ ] Cleanup is idempotent and survives app restart.
- [ ] Tests cover successful deletion, interrupted cleanup, offline-to-online revocation, and account switching.

## Verification status
The SQL Server integration tests for atomic success and audit-trigger rollback have been added. They still require a successful CI execution against SQL Server; source presence alone is not proof of passing tests.

## Android client progress (2026-12-30)

- Added `StudentAccountDeletionClient` for the authenticated request-code and confirmation endpoints.
- The client validates the six-digit OTP locally, maps non-202/non-204 responses to explicit failures, and clears locally stored session credentials only after HTTP 204.
- Added Flutter tests for authenticated request headers, successful credential cleanup, invalid/rate-limited/unavailable responses, and malformed OTP rejection.
- This is the API/session portion only. The app does not yet have a deletion settings screen, protected-media license store, or platform decryption-key erasure integration. Those remain release blockers; this client must not be represented as complete offline-content deletion.


### Android deletion screen progress (2026-12-30)
- Added a student-facing account deletion screen, reachable only from the signed-in home screen.
- The screen explains irreversible account/course access consequences and the offline-device limitation; the student must acknowledge the warning before an OTP can be requested.
- The UI distinguishes invalid code, unauthorized session, rate limiting, unavailable service, and network failure. It reports deletion as confirmed only after the API client receives HTTP 204 and clears local session credentials.
- Added widget tests for warning acknowledgement, OTP request progression, and confirmed deletion.
- Remaining release blockers: protected-media license storage/revocation, secure decryption-key erasure and playback blocking, local profile/cache cleanup beyond session credentials, interruption/restart recovery, and successful Flutter/Backend CI runs.

## Offline media license persistence foundation (2026-12-30)

- Added the `commerce.OfflineMediaLicenses` persistence model linked to a durable course entitlement and student account.
- Each record is bound to a device identifier and stores only a SHA-256 license-token digest; raw license secrets are not persisted.
- Domain rules reject validity windows longer than 180 days, enforce a non-empty bounded device identifier and 64-character hexadecimal digest, and make revocation idempotent.
- Added SQL migration `202612300001_InitialOfflineMediaLicenses.sql`, EF Core configuration, DbContext registration, and domain tests for expiry and revocation.
- This is persistence/domain groundwork only. License issuance/renewal/revocation APIs, entitlement checks at issuance, transactional deletion-time revocation, two-device enforcement, Android secure key storage, and playback enforcement are not implemented yet. Do not deploy the migration or claim offline DRM is operational until those paths and integration tests are complete.

## Offline media license issuance API (2026-12-30)

- Added authenticated student endpoint `POST /api/v1/media/offline-licenses`.
- The request identifies a course entitlement and installation/device identifier. The student identity is taken from the validated access-token subject, never from the request body.
- The application issues a cryptographically random opaque token and returns it once; persistence stores only its SHA-256 digest.
- The SQL repository checks active account status and ownership of the exact entitlement in a serializable transaction before inserting the license.
- A maximum of two distinct, unexpired, non-revoked device identifiers is enforced transactionally. Re-issuing on the same device revokes its previous active license before creating the replacement.
- Requests are subject-rate-limited. Rejected ownership/device-limit requests return conflict without issuing a token.
- Automated application tests cover opaque token creation, 180-day expiry, the two-device policy passed to persistence, rejection, and invalid identifiers.

**Security limitation / release blocker:** the submitted `DeviceId` is currently a client-provided installation identifier, not a hardware-backed or cryptographically attested device identity. A modified client could attempt to spoof new identifiers. Before production DRM, bind installations to a registered public key held in Android Keystore and require signed challenges for issuance/renewal/revocation. Also pending: SQL Server integration tests for serializable concurrency, deletion-time license revocation, Android encrypted license/key storage, playback enforcement, and key destruction. Do not represent this endpoint as sufficient anti-copy protection on its own.

## Android device-key proof and license revocation (2026-12-31)

- License issuance no longer accepts a caller-selected device identifier. The Android client must provide an EC P-256 SubjectPublicKeyInfo public key generated by Android Keystore, a 32-byte random nonce, a Unix-millisecond timestamp, and an ECDSA/SHA-256 signature in RFC 3279 DER format.
- The server derives the device identifier as uppercase hexadecimal SHA-256 of the public-key SPKI bytes. The signature covers this exact UTF-8 canonical payload, with newline separators and no trailing newline:
  `EduPlatform.OfflineLicense.v1\n{studentGuid:D}\n{entitlementGuid:D}\n{deviceFingerprint}\n{nonceBase64}\n{timestampUnixMs}`
- The timestamp must be within five minutes of server UTC. The nonce digest is persisted with a filtered unique index and checked inside the serializable issuance transaction; a nonce can authorize only one license.
- The public key is stored with the license record. Previous active licenses for the same fingerprint are revoked when renewed. The two-device cap is still enforced against distinct active fingerprints.
- The device-key migration revokes legacy grants that were issued using client-supplied identifiers. Those grants cannot be treated as cryptographically device-bound.
- Student account deletion now revokes all active offline media licenses in the same SQL transaction as account deletion, session revocation, OTP consumption, and audit insertion. Any failure rolls back the full operation.

**Android implementation remains pending:** generate and retain the P-256 private key in Android Keystore, sign the canonical payload, and securely store the returned license token and media decryption key. The API proof does not itself encrypt downloaded media or prevent playback after local tampering; playback must verify a signed, device-bound license and require key destruction/revocation handling. SQL Server integration tests for nonce replay, concurrent device issuance, and deletion rollback with actual license rows are still required.
