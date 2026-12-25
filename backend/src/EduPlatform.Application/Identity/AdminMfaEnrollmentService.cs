using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Enrolls TOTP and issues one-time recovery codes for a provisioned administrator.</summary>
public sealed class AdminMfaEnrollmentService(
    IAdminAccountRepository accountRepository,
    IAdminRecoveryCodeRepository recoveryCodeRepository,
    IAdminTotpService totpService,
    IAdminRecoveryCodeGenerator recoveryCodeGenerator,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider)
{
    public async Task<AdminTotpEnrollment> BeginAsync(Guid adminAccountId, string issuer, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(adminAccountId, cancellationToken);
        if (account is null || account.Status != AdminAccountStatus.PendingMfaEnrollment)
            throw new InvalidOperationException("Administrator is not eligible for initial MFA enrollment.");

        var secret = totpService.GenerateSecret();
        return new AdminTotpEnrollment(secret, totpService.CreateProvisioningUri(issuer, account.Username, secret));
    }

    public async Task<IReadOnlyList<string>> ConfirmAsync(
        Guid adminAccountId, string secret, string verificationCode, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(adminAccountId, cancellationToken);
        if (account is null || account.Status != AdminAccountStatus.PendingMfaEnrollment)
            throw new InvalidOperationException("Administrator is not eligible for initial MFA enrollment.");

        var now = timeProvider.GetUtcNow();
        if (!totpService.VerifyCode(secret, verificationCode, now))
            throw new InvalidOperationException("The TOTP verification code is invalid.");

        var recoveryCodes = recoveryCodeGenerator.Generate(10);
        var entities = recoveryCodes
            .Select(code => AdminRecoveryCode.Create(adminAccountId, recoveryCodeGenerator.Hash(code), now))
            .ToArray();

        account.EnableTotp(totpService.ProtectSecret(secret), now);
        // Both the account transition and recovery-code inserts are tracked by the same
        // scoped DbContext and committed by one SaveChanges transaction.
        await recoveryCodeRepository.AddRangeAsync(entities, cancellationToken);
        await accountRepository.SaveChangesAsync(cancellationToken);

        await auditRepository.AppendAsync(
            SecurityAuditEvent.Create(now, "admin.mfa.enrolled", adminAccountId, null, "success", "admin"),
            cancellationToken);
        return recoveryCodes;
    }
}

public sealed record AdminTotpEnrollment(string Secret, string ProvisioningUri);
