# Initial administrator bootstrap

This is a controlled, out-of-band operation. There is intentionally no public HTTP endpoint for creating the first administrator.

## Preconditions

1. Apply all backend SQL Server migrations, including `202612250006_InitialAdminIdentity`, `202612250007_InitialAdminRbac`, `202612250008_InitialSecurityAuditEvents`, and `202612250009_PreventAdminTotpReplay`, to the target database.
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

The command prompts for a password if `EDUPLATFORM_ADMIN_PASSWORD` is not supplied. Use a unique password of at least 16 characters. Avoid placing passwords in command-line arguments or source files.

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

A second bootstrap attempt after the administrator is active is rejected. The current implementation does not provide an administrator self-service TOTP replacement, recovery-code rotation, or privileged account-reset workflow. A recovery code permits one emergency sign-in, but does not by itself enroll a replacement authenticator or issue new recovery codes.

### Lost authenticator or exhausted recovery codes

Until a separately reviewed recovery workflow is implemented:

- Do not use the initial bootstrap command to reset an active administrator; it intentionally refuses to do so.
- Do not reset MFA, change account status, insert recovery-code hashes, or assign privileged roles through ad hoc SQL.
- Do not treat possession of a logged-in browser session alone as proof sufficient to replace MFA.
- Stop privileged administration and escalate to the designated system owner and database/security operators for a documented, independently authorized recovery decision.
- Record the incident and all approved operator actions in the organization's change/incident record. The application currently has no supported in-product workflow to perform this recovery.

This is an explicit operational limitation, not a supported recovery procedure. Before production launch, approve and implement a recovery process with independent identity verification, dual control, audit evidence, session revocation, TOTP replacement, and fresh one-time recovery codes. Define the lost-device, lost-password, and exhausted-recovery-code cases separately.

### Rate limiting deployment limitation

The current `identity-otp` limiter is a process-local fixed-window limit of four requests per minute, partitioned by remote IP. It is shared by administrator sign-in, recovery-code sign-in, refresh, and logout endpoints. It is not a distributed or account-partitioned abuse control. Production deployment must not rely on it as the sole brute-force defense when multiple API instances are used. A distributed limiter, account-aware throttling, alerting, and trusted-proxy configuration must be designed and tested before production exposure.


## Security audit storage

- Migration `202612250008_InitialSecurityAuditEvents` creates the `identity.SecurityAuditEvents` table and its account/time and event/time indexes.
- SQL Server rejects ordinary `UPDATE` and `DELETE` statements against audit rows through the append-only trigger. Database administrators with permissions to disable triggers or alter the schema remain privileged and must be controlled through database operations policy.
- Apply migrations `202612250008_InitialSecurityAuditEvents` and `202612250009_PreventAdminTotpReplay` before starting the API or running the initial administrator bootstrap; authentication and session workflows append security events and persist the last accepted TOTP step.
