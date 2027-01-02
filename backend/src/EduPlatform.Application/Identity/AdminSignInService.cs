using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Verifies administrator password and a second factor before creating a privileged session.</summary>
public sealed class AdminSignInService(
    IAdminAccountRepository accountRepository,
    IAdminPasswordHasher passwordHasher,
    IAdminTotpService totpService,
    IAdminRecoveryCodeRepository recoveryCodeRepository,
    IAdminRecoveryCodeGenerator recoveryCodeGenerator,
    AdminSessionService sessionService,
    ISecurityAuditRepository auditRepository,
    IAdminIdentityTransaction identityTransaction,
    TimeProvider timeProvider)
{
    // Precomputed PBKDF2 hash keeps the unknown-user path to one password verification.
    private const string DummyPasswordHash = "pbkdf2-sha256$600000$jzwqHW5LkHGlwtjw47akkQ==$rcMUi81M31XQpOlO9PhrfkBynqUWKeJrx5DKtkz19W4=";

    public async Task<CreatedAdminSession?> SignInAsync(
        string username, string password, string totpCode, string? deviceLabel, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(username, cancellationToken);
        var passwordValid = passwordHasher.Verify(password ?? string.Empty, account?.PasswordHash ?? DummyPasswordHash);
        var now = timeProvider.GetUtcNow();

        if (account is { Status: AdminAccountStatus.Active } && account.IsLockedOut(now))
            return await RejectAsync(account.Id, now, "admin.sign_in.locked_out", cancellationToken);

        long? matchingTotpStep = null;
        if (account is { Status: AdminAccountStatus.Active, TotpSecretEncrypted: { Length: > 0 } encryptedSecret } &&
            passwordValid)
        {
            try
            {
                var secret = totpService.UnprotectSecret(encryptedSecret);
                matchingTotpStep = totpService.FindMatchingTimeStep(secret, totpCode ?? string.Empty, now);
            }
            catch (System.Security.Cryptography.CryptographicException) { matchingTotpStep = null; }
            catch (FormatException) { matchingTotpStep = null; }
        }

        if (account is null || account.Status != AdminAccountStatus.Active || !passwordValid || matchingTotpStep is null)
            return await RejectAsync(account?.Id, now, "admin.sign_in.failed", cancellationToken);

        var outcome = await identityTransaction.ExecuteAsync(
            async ct =>
            {
                if (!await accountRepository.TryConsumeTotpStepAsync(account.Id, matchingTotpStep.Value, now, ct))
                    return new TotpSignInOutcome(false, null);

                await accountRepository.ClearFailedSignInAttemptsAsync(account.Id, now, ct);
                var session = await sessionService.CreateAsync(account.Id, deviceLabel, ct);
                if (session is not null)
                {
                    await auditRepository.AppendAsync(
                        SecurityAuditEvent.Create(now, "admin.sign_in.success", account.Id, session.SessionId, "success", "admin"),
                        ct);
                }
                return new TotpSignInOutcome(true, session);
            },
            result => result.StepConsumed && result.Session is not null,
            cancellationToken);

        if (outcome.Session is null)
            return await RejectAsync(account.Id, now, "admin.sign_in.failed", cancellationToken);

        return outcome.Session;
    }

    public async Task<CreatedAdminSession?> SignInWithRecoveryCodeAsync(
        string username, string password, string recoveryCode, string? deviceLabel, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(username, cancellationToken);
        var passwordValid = passwordHasher.Verify(password ?? string.Empty, account?.PasswordHash ?? DummyPasswordHash);
        var now = timeProvider.GetUtcNow();

        if (account is { Status: AdminAccountStatus.Active } && account.IsLockedOut(now))
            return await RejectAsync(account.Id, now, "admin.recovery_sign_in.locked_out", cancellationToken);

        if (account is null || account.Status != AdminAccountStatus.Active || !passwordValid)
            return await RejectAsync(account?.Id, now, "admin.recovery_sign_in.failed", cancellationToken);

        var codeHash = recoveryCodeGenerator.Hash(string.IsNullOrWhiteSpace(recoveryCode)
            ? "invalid-recovery-code"
            : recoveryCode);
        var replacementRecoveryCodes = recoveryCodeGenerator.Generate(10);
        var replacementRecoveryEntities = replacementRecoveryCodes
            .Select(code => AdminRecoveryCode.Create(account.Id, recoveryCodeGenerator.Hash(code), now))
            .ToArray();
        var outcome = await identityTransaction.ExecuteAsync(
            async ct =>
            {
                if (!await recoveryCodeRepository.TryConsumeAsync(account.Id, codeHash, now, ct))
                    return new RecoverySignInOutcome(false, null, Array.Empty<string>());

                await accountRepository.ClearFailedSignInAttemptsAsync(account.Id, now, ct);
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.recovery_code.consumed", account.Id, null, "success", "admin"),
                    ct);
                await recoveryCodeRepository.RevokeAllUnconsumedAsync(account.Id, now, ct);
                await recoveryCodeRepository.AddRangeAsync(replacementRecoveryEntities, ct);
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.recovery_codes.rotated", account.Id, null, "success", "admin"),
                    ct);
                var session = await sessionService.CreateAsync(account.Id, deviceLabel, ct);
                if (session is not null)
                {
                    await auditRepository.AppendAsync(
                        SecurityAuditEvent.Create(now, "admin.recovery_sign_in.success", account.Id, session.SessionId, "success", "admin"),
                        ct);
                }
                return new RecoverySignInOutcome(true, session, replacementRecoveryCodes);
            },
            result => result.CodeConsumed && result.Session is not null,
            cancellationToken);

        if (!outcome.CodeConsumed)
            return await RejectAsync(account.Id, now, "admin.recovery_sign_in.failed", cancellationToken);

        if (outcome.Session is null)
            return await RejectAsync(account.Id, now, "admin.sign_in.failed", cancellationToken);

        return outcome.Session with { RecoveryCodes = outcome.RecoveryCodes };
    }

    private sealed record TotpSignInOutcome(bool StepConsumed, CreatedAdminSession? Session);
    private sealed record RecoverySignInOutcome(
        bool CodeConsumed, CreatedAdminSession? Session, IReadOnlyList<string> RecoveryCodes);

    private Task<AdminAccount?> FindAccountAsync(string username, CancellationToken cancellationToken)
    {
        var normalizedUsername = username?.Trim().ToUpperInvariant() ?? string.Empty;
        return normalizedUsername.Length is >= 3 and <= 64
            ? accountRepository.GetByNormalizedUsernameAsync(normalizedUsername, cancellationToken)
            : Task.FromResult<AdminAccount?>(null);
    }

    private async Task<CreatedAdminSession?> RejectAsync(
        Guid? adminAccountId, DateTimeOffset now, string eventType, CancellationToken cancellationToken)
    {
        if (adminAccountId is Guid accountId && eventType is "admin.sign_in.failed" or "admin.recovery_sign_in.failed")
            await accountRepository.RegisterFailedSignInAsync(accountId, now, cancellationToken);

        await auditRepository.AppendAsync(
            SecurityAuditEvent.Create(now, eventType, adminAccountId, null, "rejected", "admin"),
            cancellationToken);
        return null;
    }
}
