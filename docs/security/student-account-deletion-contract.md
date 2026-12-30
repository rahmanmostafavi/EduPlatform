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
