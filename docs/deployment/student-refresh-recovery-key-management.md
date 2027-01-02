# Student Refresh Recovery Key Management

The student refresh lost-response recovery feature requires a dedicated AES-256 key. It must not reuse the administrator MFA recovery key or any other application encryption key.

## Required configuration

Set these environment variables for every API instance before deploying the refresh-recovery endpoint:

- `StudentSecurity__RefreshRecovery__ActiveKeyId=student-v1`
- `StudentSecurity__RefreshRecovery__Keys__student-v1=[base64-encoded 32-byte key]`

Generate a key in a trusted deployment environment:

```bash
openssl rand -base64 32
```

Store the output in the deployment secret manager. Do not commit the key to the repository, place it in appsettings files, log it, or send it through source control or chat. The key identifier may contain only letters, digits, dot, underscore, and hyphen, up to 100 characters.

A missing, malformed, or unavailable key causes protection/decryption to fail closed. Do not configure a default development or production key in source.

## Key rotation

1. Generate a new independent 32-byte key and assign a new key ID.
2. Deploy the new key alongside the old key to every API instance.
3. Change the active key ID to the new key ID.
4. Keep the old key available for decryption until all recovery windows encrypted with it have expired and the operational deployment grace period has elapsed.
5. Remove the old key only after confirming no valid recovery payload can still require it.

Do not remove an old key during a rolling deployment while instances may still issue recovery payloads using that key.

## Runtime behavior

- AES-256-GCM is used with a fresh 96-bit nonce and 128-bit authentication tag for each payload.
- Associated data binds the consumed-token hash, session ID, token-family ID, student account ID, request ID, and recovery expiry.
- Recovery is allowed for at most 120 seconds after the original rotation.
- Recovery does not extend refresh-token expiry or change session state.
- A different request ID for the same consumed refresh token remains a replay event and revokes the token family.
- Every refresh attempt remains subject to the existing distributed rate limiter.

## Release gate

Before production enablement, verify that all API instances have the same active key ID and required key ring, secrets are backed up under the organization's key-management policy, and SQL Server plus Android CI pass on the release commit. Never use a shared key across staging and production.
