using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Enrolls TOTP and issues one-time recovery codes for a provisioned administrator.</summary>
public sealed class AdminMfaEnrollmentService(
    IAdminAccountRepository accountRepository,
    IAdminRecoveryCodeRepository recoveryCodeRepository,
    IAdminTotpService totpService,
    IAdminRecoveryCodeGenerator recoveryCodeGenerator,
    ISecurityAuditRepository auditRepository,
    IAdminIdentityTransaction identityTransaction,
    TimeProvider timeProvider)
{
    public async Task<AdminTotpEnrollment> BeginAsync(Guid adminAccountId, string issuer, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(adminAccountId, cancellationToken);
        if (account is null || account.Status != AdminAccountStatus.PendingMfaEnrollment)
            throw new InvalidOperationException("Administrator is not eligible for initial MFA enrollment.");

        string secret;
        if (string.IsNullOrWhiteSpace(account.TotpSecretEncrypted))
        {
            secret = totpService.GenerateSecret();
            account.SetPendingTotpSecret(totpService.ProtectSecret(secret), timeProvider.GetUtcNow());
            await accountRepository.SaveChangesAsync(cancellationToken);
        }
        else
        {
            secret = totpService.UnprotectSecret(account.TotpSecretEncrypted);
        }

        return new AdminTotpEnrollment(secret, totpService.CreateProvisioningUri(issuer, account.Username, secret));
    }

    public async Task<IReadOnlyList<string>> ConfirmAsync(
        Guid adminAccountId, string verificationCode, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(adminAccountId, cancellationToken);
        if (account is null || account.Status != AdminAccountStatus.PendingMfaEnrollment ||
            string.IsNullOrWhiteSpace(account.TotpSecretEncrypted))
            throw new InvalidOperationException("Administrator is not eligible for initial MFA enrollment.");

        var now = timeProvider.GetUtcNow();
        var secret = totpService.UnprotectSecret(account.TotpSecretEncrypted);
        var acceptedTimeStep = totpService.FindMatchingTimeStep(secret, verificationCode, now);
        if (acceptedTimeStep is null)
            throw new InvalidOperationException("The TOTP verification code is invalid.");

        var recoveryCodes = recoveryCodeGenerator.Generate(10);
        var entities = recoveryCodes
            .Select(code => AdminRecoveryCode.Create(adminAccountId, recoveryCodeGenerator.Hash(code), now))
            .ToArray();

        return await identityTransaction.ExecuteAsync(
            async ct =>
            {
                account.EnableTotp(now, acceptedTimeStep.Value);
                await recoveryCodeRepository.AddRangeAsync(entities, ct);
                await accountRepository.SaveChangesAsync(ct);
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.mfa.enrolled", adminAccountId, null, "success", "admin"), ct);
                return recoveryCodes;
            },
            _ => true,
            cancellationToken);
    }
}

public sealed record AdminTotpEnrollment(\n    string Secret, string ProvisioningUri, string? RecoveryHandle = null, DateTimeOffset? ExpiresAt = null);
