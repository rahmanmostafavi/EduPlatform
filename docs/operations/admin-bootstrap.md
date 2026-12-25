# Initial administrator bootstrap

This is a one-time, out-of-band operation. There is intentionally no public HTTP endpoint for creating the first administrator.

## Preconditions

1. Apply the backend SQL Server migrations, including `202612250006_InitialAdminIdentity`, to the target database.
2. Run this command from a trusted operations workstation with a secure terminal.
3. Supply the database connection string and a deployment-managed TOTP encryption key. The encryption key must be base64 for exactly 32 random bytes.

Example environment variables (PowerShell):

```powershell
$env:ConnectionStrings__EduPlatform = "<SQL Server connection string>"
$env:AdminSecurity__TotpEncryptionKey = "<base64-encoded 32-byte key>"
dotnet run --project tools/AdminBootstrap
Remove-Item Env:ConnectionStrings__EduPlatform
```

The command prompts for a password if `EDUPLATFORM_ADMIN_PASSWORD` is not supplied. Use a unique password of at least 16 characters. Avoid placing passwords in command-line arguments or source files.

## What the command does

- Creates the initial account with username `admin` only if no administrator account exists.
- Requires the operator to add the generated TOTP secret to Google Authenticator and verify a live six-digit code.
- Activates the administrator only after successful TOTP verification.
- Generates and displays 10 one-time recovery codes. Store them in an approved secrets vault or password manager; the database stores only their hashes.
- Does not print or persist the password. The TOTP secret and recovery codes are displayed once in the terminal and must not be copied into logs, tickets, screenshots, or Git.

The operation is intentionally non-idempotent: a second bootstrap attempt is rejected. For a lost MFA device, use a separately authorized recovery procedure; do not rerun bootstrap or manually insert an administrator row.
