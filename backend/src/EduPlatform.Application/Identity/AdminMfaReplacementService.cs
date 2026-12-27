using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Replaces an administrator authenticator only after password and existing-factor proof.</summary>
public sealed class AdminMfaReplacementService(
    IAdminAccountRepository accountRepository,
    IAdminPasswordHasher passwordHasher,
    IAdminTotpService totpService,
    IAdminRecoveryCodeRepository recoveryCodeRepository,
    IAdminRecoveryCodeGenerator recoveryCodeGenerator,
    IAdminSessionRepository sessionRepository,
    AdminSessionService sessionService,
    ISecurityAuditRepository auditRepository,
    IAdminIdentityTransaction identityTransaction,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan ReplacementChallengeLifetime = TimeSpan.FromMinutes(10);

    public async Task<AdminTotpEnrollment> BeginAsync(
        Guid adminAccountId,
        string password,
        string? currentTotpCode,
        string? recoveryCode,
        string issuer,
        CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(adminAccountId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var hasTotpProof = !string.IsNullOrWhiteSpace(currentTotpCode);
        var hasRecoveryProof = !string.IsNullOrWhiteSpace(recoveryCode);

        if (account is null || account.Status != AdminAccountStatus.Active ||
            !passwordHasher.Verify(password ?? string.Empty, account.PasswordHash) ||
            hasTotpProof == hasRecoveryProof ||
            (hasTotpProof && currentTotpCode!.Length > 16) ||
            (hasRecoveryProof && recoveryCode!.Length > 128))
        {
            await RecordRejectedBeginAsync(adminAccountId, now, cancellationToken);
            throw new InvalidOperationException("Administrator re-authentication failed.");
        }

        long? acceptedTotpStep = null;
        if (hasTotpProof)
        {
            try
            {
                var currentSecret = totpService.UnprotectSecret(account.TotpSecretEncrypted ?? string.Empty);
                acceptedTotpStep = totpService.FindMatchingTimeStep(currentSecret, currentTotpCode!, now);
            }
            catch (FormatException) { }
            catch (ArgumentException) { }
            catch (System.Security.Cryptography.CryptographicException) { }

            if (acceptedTotpStep is null ||
                (account.LastTotpAcceptedStep is long lastStep && acceptedTotpStep.Value <= lastStep))
            {
                await RecordRejectedBeginAsync(adminAccountId, now, cancellationToken);
                throw new InvalidOperationException("Administrator re-authentication failed.");
            }
        }

        var secret = totpService.GenerateSecret();
        var encryptedSecret = totpService.ProtectSecret(secret);
        var accepted = await identityTransaction.ExecuteAsync(
            async ct =>
            {
                if (hasTotpProof)
                {
                    if (!await accountRepository.TryConsumeTotpStepAsync(
                            adminAccountId, acceptedTotpStep!.Value, now, ct))
                        return false;
                }
                else
                {
                    var hash = recoveryCodeGenerator.Hash(recoveryCode!);
                    if (!await recoveryCodeRepository.TryConsumeAsync(adminAccountId, hash, now, ct))
                        return false;
                    await auditRepository.AppendAsync(
                        SecurityAuditEvent.Create(now, "admin.recovery_code.consumed", adminAccountId,
                            null, "success", "admin"), ct);
                }

                account.SetPendingTotpReplacement(encryptedSecret, now + ReplacementChallengeLifetime, now);
                await accountRepository.SaveChangesAsync(ct);
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.mfa.replacement.started",
                        adminAccountId, null, "success", "admin"), ct);
                return true;
            },
            result => result,
            cancellationToken);

        if (!accepted)
        {
            await RecordRejectedBeginAsync(adminAccountId, now, cancellationToken);
            throw new InvalidOperationException("Administrator re-authentication failed.");
        }

        return new AdminTotpEnrollment(
            secret, totpService.CreateProvisioningUri(issuer, account.Username, secret));
    }

    private Task RecordRejectedBeginAsync(Guid adminAccountId, DateTimeOffset now, CancellationToken cancellationToken) =>
        auditRepository.AppendAsync(
            SecurityAuditEvent.Create(now, "admin.mfa.replacement.begin.failed",
                adminAccountId, null, "rejected", "admin"), cancellationToken);

    public async Task<AdminMfaReplacementResult?> ConfirmAsync(
        Guid adminAccountId,
        string password,
        string? currentTotpCode,
        string? recoveryCode,
        string newTotpCode,
        string? deviceLabel,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(newTotpCode) || newTotpCode.Length > 16 ||
            string.IsNullOrWhiteSpace(password) || password.Length > 1024 ||
            (!string.IsNullOrWhiteSpace(currentTotpCode) && currentTotpCode.Length > 16) ||
            (!string.IsNullOrWhiteSpace(recoveryCode) && recoveryCode.Length > 128))
            return null;

        var account = await accountRepository.GetByIdAsync(adminAccountId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (account is null || account.Status != AdminAccountStatus.Active ||
            string.IsNullOrWhiteSpace(account.TotpSecretEncrypted) ||
            string.IsNullOrWhiteSpace(account.TotpReplacementSecretEncrypted) ||
            account.TotpReplacementExpiresAt is null || account.TotpReplacementExpiresAt <= now ||
            !passwordHasher.Verify(password, account.PasswordHash))
            return null;

        var hasTotpProof = !string.IsNullOrWhiteSpace(currentTotpCode);
        var hasRecoveryProof = !string.IsNullOrWhiteSpace(recoveryCode);
        if (hasTotpProof == hasRecoveryProof) return null;

        long? acceptedNewStep;
        try
        {
            var pendingSecret = totpService.UnprotectSecret(account.TotpReplacementSecretEncrypted);
            acceptedNewStep = totpService.FindMatchingTimeStep(pendingSecret, newTotpCode, now);
        }
        catch (FormatException) { return null; }
        catch (ArgumentException) { return null; }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
        if (acceptedNewStep is null) return null;

        if (hasTotpProof)
        {
            long? acceptedCurrentStep;
            try
            {
                var oldSecret = totpService.UnprotectSecret(account.TotpSecretEncrypted);
                acceptedCurrentStep = totpService.FindMatchingTimeStep(oldSecret, currentTotpCode!, now);
            }
            catch (FormatException) { return null; }
            catch (ArgumentException) { return null; }
            catch (System.Security.Cryptography.CryptographicException) { return null; }

            if (acceptedCurrentStep is null ||
                (account.LastTotpAcceptedStep is long lastAcceptedStep && acceptedCurrentStep.Value <= lastAcceptedStep) ||
                acceptedNewStep.Value < acceptedCurrentStep.Value)
                return null;
        }

        if (account.LastTotpAcceptedStep is long lastStep && acceptedNewStep.Value <= lastStep)
            return null;

        var newRecoveryCodes = recoveryCodeGenerator.Generate(10);
        var recoveryEntities = newRecoveryCodes
            .Select(code => AdminRecoveryCode.Create(adminAccountId, recoveryCodeGenerator.Hash(code), now))
            .ToArray();

        var created = await identityTransaction.ExecuteAsync(
            async ct =>
            {
                if (hasRecoveryProof)
                {
                    var hash = recoveryCodeGenerator.Hash(recoveryCode!);
                    if (!await recoveryCodeRepository.TryConsumeAsync(adminAccountId, hash, now, ct))
                        return null;
                    await auditRepository.AppendAsync(
                        SecurityAuditEvent.Create(now, "admin.recovery_code.consumed", adminAccountId,
                            null, "success", "admin"), ct);
                }

                account.ReplaceTotp(now, acceptedNewStep.Value);
                await accountRepository.SaveChangesAsync(ct);
                await recoveryCodeRepository.RevokeAllUnconsumedAsync(adminAccountId, now, ct);
                await recoveryCodeRepository.AddRangeAsync(recoveryEntities, ct);
                await sessionRepository.RevokeAllActiveAsync(adminAccountId, now, ct);
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.mfa.replaced", adminAccountId, null, "success", "admin"), ct);
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.recovery_codes.rotated", adminAccountId, null, "success", "admin"), ct);
                return await sessionService.CreateAsync(adminAccountId, deviceLabel, ct);
            },
            result => result is not null,
            cancellationToken);

        if (created is null)
        {
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.mfa.replacement.confirm.failed",
                    adminAccountId, null, "rejected", "admin"), cancellationToken);
            return null;
        }

        return new AdminMfaReplacementResult(created, newRecoveryCodes);
    }
}

public sealed record AdminMfaReplacementResult(
    CreatedAdminSession Session,
    IReadOnlyList<string> RecoveryCodes);
