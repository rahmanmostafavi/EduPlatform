# Initial administrator bootstrap

This is a controlled, out-of-band operation. There is intentionally no public HTTP endpoint for creating the first administrator.

## Preconditions

1. Apply all backend SQL Server migrations, including `202612250006_InitialAdminIdentity`, `202612250007_InitialAdminRbac`, `202612250008_InitialSecurityAuditEvents`, `202612250009_PreventAdminTotpReplay`, and `202612260010_AddAdminTotpReplacementChallenge`, and `202612270011_AddAdminSignInLockout`, to the target database.
2. Run this command from a trusted operations workstation with a secure terminal.
3. Supply the database connection string and a deployment-managed TOTP encryption key. The encryption key must be base64 for exactly 32 random bytes.

Example environment variables (PowerShell):

```powershell
$env:ConnectionStrings__EduPlatform = "<SQL Server connection string>"
$env:AdminSecurity__TotpEncryptionKey = "<base64-encoded 32-byte key>"
dotnet run --project tools/AdminBootstrap
Remove-Item Env:ConnectionStrings__EduPlatform
Remove-Item Env:AdminSecurity__TotpEncryptionKey
```

The command always prompts for the administrator password through a hidden terminal input; passwords are not accepted from environment variables or command-line arguments. Use a unique password of 16-256 characters. Avoid placing passwords in source files.

## What the command does

- Creates the initial account with username `admin` only if no administrator account exists.
- Assigns the built-in `SuperAdmin` role through the out-of-band bootstrap process. The role's wildcard permission is reserved for this first trusted system owner.
- If the process previously stopped during initial MFA enrollment, it resumes that pending account only when the same password is supplied. The encrypted pending TOTP secret is reused; a new secret is not generated.
- Requires the operator to add the TOTP secret to Google Authenticator and verify a live six-digit code.
- Activates the administrator only after successful TOTP verification.
- Generates and displays 10 one-time recovery codes. Store them in an approved secrets vault or password manager; the database stores only their hashes.
- Does not print or persist the password. The TOTP secret and recovery codes are displayed in the terminal and must not be copied into logs, tickets, screenshots, or Git.

## Authorization behavior

- Administrator role and permission assignments are stored in SQL Server, not copied into access tokens. Permission changes therefore take effect on the next authorized request.
- The initial administrator receives the `SuperAdmin` role. The permission matrix and delegated role catalog must be reviewed before additional administrator roles are provisioned.
- Use `RequireAdminPermission("permission.code")` on privileged endpoints. Student and teacher tokens cannot satisfy administrator permission requirements.
- `GET /api/v1/admin-auth/me/permissions` returns the active administrator's current permission codes.
- Each permission-protected request checks the administrator's active session in SQL Server; a revoked session cannot continue using an unexpired access token.
- A TOTP time step can be consumed only once for sign-in. The last accepted step is atomically advanced in SQL Server to prevent concurrent or repeated code use.

A second bootstrap attempt after the administrator is active is rejected. Active administrators must use the authenticated MFA replacement workflow; bootstrap is never an MFA reset mechanism.

### Self-service MFA replacement

1. An active administrator with the `admin.security.manage-mfa` permission calls `POST /api/v1/admin-auth/mfa/replacement/begin` with the current password and exactly one existing-factor proof: the current TOTP code or an unused recovery code. An active administrator session and permission are also required. The server atomically consumes the TOTP time step or recovery code, then stores the pending TOTP secret encrypted with a 10-minute expiry. The response contains the plaintext secret and provisioning URI once; add them to the replacement authenticator immediately.
2. Call `POST /api/v1/admin-auth/mfa/replacement/confirm` with the password, the new authenticator's current TOTP code, and exactly one existing-factor proof again. If a TOTP code was used at begin, use a newer time-step code at confirmation; the previously accepted step cannot be replayed. If a recovery code was used at begin, use a different unused recovery code or the current TOTP code at confirmation. Do not send the new secret back to the server; confirmation uses the encrypted pending secret stored by the server.
3. The server verifies the pending challenge and both factors, then performs the replacement in one SQL transaction: activate the pending encrypted TOTP secret and accepted time step, clear the pending challenge, invalidate all prior recovery codes, issue 10 new one-time recovery codes, revoke every existing administrator session, create a fresh session, and append audit events. The pending challenge cannot be confirmed after expiry.
4. The response contains the new session tokens and the 10 recovery codes. Tokens, provisioning secrets, and recovery codes are returned with `Cache-Control: no-store`; the codes are shown once. Store them in an approved secrets vault or password manager. All prior sessions and recovery codes are invalid after success.

A recovery-code sign-in at `POST /api/v1/admin-auth/sign-in/recovery` also rotates the recovery-code set in the same transaction. The response includes 10 new one-time codes, so an administrator who has lost the authenticator can sign in with a remaining code, receive a fresh set, and use distinct unused codes as the existing-factor proofs at begin and confirm. Each proof is consumed once. The consumed code and all previously issued unused codes are invalidated. If session creation or audit persistence fails, the transaction rolls back and the original code remains usable.

### Lost password and exhausted factors

If the administrator has no valid TOTP code or recovery code, self-service replacement is not possible. Do not use the initial bootstrap command to reset an active administrator. Do not reset MFA, change account status, insert recovery-code hashes, or assign privileged roles through ad hoc SQL.

Stop privileged administration and escalate to the designated system owner and database/security operators for an independently authorized, dual-control recovery decision. Verify identity out of band, document approvals and operator actions, revoke existing sessions, replace TOTP, issue fresh recovery codes, and retain the evidence in the organization's incident/change record. This out-of-band path is for loss of all factors or password; it is not an ordinary HTTP reset endpoint.

### Rate limiting deployment limitation

If an audit append fails during a denied refresh operation, the surrounding administrator identity transaction must roll back any token-family revocation performed by that operation; the API must not commit an unaudited security-state change.

Administrator session security audit events include successful session creation, refresh, and logout; refresh-token reuse detection; and denied refresh attempts involving inactive administrators or unusable sessions. These events identify the administrator and session but never include raw refresh tokens or other credentials.

The current `identity-otp` limiter is a process-local fixed-window limit of four requests per minute, partitioned by remote IP. It is shared by administrator sign-in, recovery-code sign-in, refresh, logout, and MFA replacement begin/confirm endpoints. It is not a distributed or account-partitioned abuse control. Production deployment must not rely on it as the sole brute-force defense when multiple API instances are used. A distributed limiter, account-aware throttling, alerting, and trusted-proxy configuration must be designed and tested before production exposure.


## Security audit storage

- Migration `202612250008_InitialSecurityAuditEvents` creates the `identity.SecurityAuditEvents` table and its account/time and event/time indexes.
- SQL Server rejects ordinary `UPDATE` and `DELETE` statements against audit rows through the append-only trigger. Database administrators with permissions to disable triggers or alter the schema remain privileged and must be controlled through database operations policy.
- Apply migrations `202612250008_InitialSecurityAuditEvents`, `202612250009_PreventAdminTotpReplay`, and `202612260010_AddAdminTotpReplacementChallenge`, and `202612270011_AddAdminSignInLockout` before starting the API or running the initial administrator bootstrap; authentication and session workflows append security events, persist the last accepted TOTP step, and enforce administrator sign-in lockout.
