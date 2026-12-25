using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Verifies administrator password and TOTP before creating a privileged session.</summary>
public sealed class AdminSignInService(
    IAdminAccountRepository accountRepository,
    IAdminPasswordHasher passwordHasher,
    IAdminTotpService totpService,
    AdminSessionService sessionService,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider)
{
    private const string DummyPassword = "not-a-real-admin-password-used-for-timing-equalization";
    private readonly string _dummyPasswordHash = passwordHasher.Hash(DummyPassword);

    public async Task<CreatedAdminSession?> SignInAsync(
        string username, string password, string totpCode, string? deviceLabel, CancellationToken cancellationToken)
    {
        var normalizedUsername = username?.Trim().ToUpperInvariant() ?? string.Empty;
        var account = normalizedUsername.Length is >= 3 and <= 64
            ? await accountRepository.GetByNormalizedUsernameAsync(normalizedUsername, cancellationToken)
            : null;

        var storedHash = account?.PasswordHash ?? _dummyPasswordHash;
        var passwordValid = passwordHasher.Verify(password ?? string.Empty, storedHash);

        var now = timeProvider.GetUtcNow();
        var totpValid = false;
        if (account?.TotpSecretEncrypted is { Length: > 0 } encryptedSecret)
        {
            try
            {
                var secret = totpService.UnprotectSecret(encryptedSecret);
                totpValid = totpService.VerifyCode(secret, totpCode ?? string.Empty, now);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                totpValid = false;
            }
            catch (FormatException)
            {
                totpValid = false;
            }
        }

        if (account is null || account.Status != AdminAccountStatus.Active || !passwordValid || !totpValid)
        {
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.sign_in.failed", account?.Id, null, "rejected", "admin"),
                cancellationToken);
            return null;
        }

        var session = await sessionService.CreateAsync(account.Id, deviceLabel, cancellationToken);
        if (session is null)
        {
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.sign_in.failed", account.Id, null, "session_limit", "admin"),
                cancellationToken);
        }
        return session;
    }
}
