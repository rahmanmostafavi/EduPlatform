using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
    TimeProvider timeProvider,
    IAdminMfaRecoveryResultRepository recoveryResultRepository,
    IAdminMfaRecoveryResultProtector recoveryResultProtector)
{
    private static readonly TimeSpan ReplacementChallengeLifetime = TimeSpan.FromMinutes(10);

    private sealed record ConfirmOutcome(CreatedAdminSession? Session, bool InvalidProof, Guid? RecoveryResultId = null);

    private async Task<AdminMfaReplacementResult?> RejectConfirmAsync(
        Guid adminAccountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (adminAccountId != Guid.Empty)
            await accountRepository.RegisterFailedSignInAsync(adminAccountId, now, cancellationToken);
        return null;
    }

    public async Task<AdminMfaRecoveryResultPayload?> RetrieveRecoveryResultAsync(
        string? recoveryHandle, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(recoveryHandle) || recoveryHandle.Length > 128)
            return null;

        var handleHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recoveryHandle)));
        var stored = await recoveryResultRepository.GetByHandleHashAsync(handleHash, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (stored is null)
            return null;
        if (stored.ExpiresAt <= now || string.IsNullOrWhiteSpace(stored.KeyId))
        {
            await AuditRecoveryResultDeniedAsync(stored.AdminAccountId, null, now, cancellationToken);
            return null;
        }

        try
        {
            var plaintext = recoveryResultProtector.Decrypt(
                stored.KeyId, stored.Id, stored.AdminAccountId, stored.ExpiresAt,
                stored.Ciphertext, stored.Nonce, stored.Tag);
            var payload = JsonSerializer.Deserialize<AdminMfaRecoveryResultPayload>(plaintext);
            if (payload is null || payload.AdminAccountId != stored.AdminAccountId ||
                payload.SessionId == Guid.Empty || string.IsNullOrWhiteSpace(payload.RefreshToken) ||
                payload.RecoveryCodes is null || payload.RecoveryCodes.Count != 10 ||
                payload.RecoveryCodes.Any(string.IsNullOrWhiteSpace))
            {
                await AuditRecoveryResultDeniedAsync(stored.AdminAccountId, null, now, cancellationToken);
                return null;
            }

            var sessionHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload.RefreshToken)));
            var session = await sessionRepository.GetByRefreshTokenHashAsync(sessionHash, cancellationToken);
            var account = await accountRepository.GetByIdAsync(payload.AdminAccountId, cancellationToken);
            if (session is null || session.Id != payload.SessionId ||
                session.AdminAccountId != payload.AdminAccountId ||
                session.RefreshTokenExpiresAt != payload.RefreshTokenExpiresAt ||
                !session.IsUsable(now, TimeSpan.FromDays(30)) ||
                account is null || account.Status != AdminAccountStatus.Active)
            {
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.mfa.recovery_result.retrieval.denied",
                        stored.AdminAccountId, payload.SessionId, "denied", "admin"), cancellationToken);
                return null;
            }

            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.mfa.recovery_result.retrieved",
                    stored.AdminAccountId, payload.SessionId, "success", "admin"), cancellationToken);
            return payload;
        }
        catch (CryptographicException)
        {
            await AuditRecoveryResultDeniedAsync(stored.AdminAccountId, null, now, cancellationToken);
            return null;
        }
        catch (JsonException)
        {
            await AuditRecoveryResultDeniedAsync(stored.AdminAccountId, null, now, cancellationToken);
            return null;
        }
    }

    private Task AuditRecoveryResultDeniedAsync(
        Guid adminAccountId, Guid? sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
        auditRepository.AppendAsync(
            SecurityAuditEvent.Create(now, "admin.mfa.recovery_result.retrieval.denied",
                adminAccountId, sessionId, "denied", "admin"), cancellationToken);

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

        if (account is null || account.Status != AdminAccountStatus.Active || account.IsLockedOut(now) ||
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
        var recoveryHandle = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var recoveryHandleHash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(recoveryHandle)));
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

                await accountRepository.ClearFailedSignInAttemptsAsync(adminAccountId, now, ct);
                account.SetPendingTotpReplacement(encryptedSecret, now + ReplacementChallengeLifetime, now, recoveryHandleHash);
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
            secret, totpService.CreateProvisioningUri(issuer, account.Username, secret),\n            recoveryHandle, now + ReplacementChallengeLifetime);
    }

    private async Task RecordRejectedBeginAsync(Guid adminAccountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (adminAccountId != Guid.Empty)
            await accountRepository.RegisterFailedSignInAsync(adminAccountId, now, cancellationToken);
        await auditRepository.AppendAsync(
            SecurityAuditEvent.Create(now, "admin.mfa.replacement.begin.failed",
                adminAccountId, null, "rejected", "admin"), cancellationToken);
    }

    public async Task<AdminMfaReplacementResult?> ConfirmAsync(
        Guid adminAccountId,
        string password,
        string? currentTotpCode,
        string? recoveryCode,
        string newTotpCode,
        string? deviceLabel,
        string? recoveryHandle,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (string.IsNullOrWhiteSpace(recoveryHandle) || recoveryHandle.Length > 128 ||
            string.IsNullOrWhiteSpace(newTotpCode) || newTotpCode.Length > 16 ||
            string.IsNullOrWhiteSpace(password) || password.Length > 1024 ||
            (!string.IsNullOrWhiteSpace(currentTotpCode) && currentTotpCode.Length > 16) ||
            (!string.IsNullOrWhiteSpace(recoveryCode) && recoveryCode.Length > 128))
            return await RejectConfirmAsync(adminAccountId, now, cancellationToken);

        var account = await accountRepository.GetByIdAsync(adminAccountId, cancellationToken);
        if (account is null || account.Status != AdminAccountStatus.Active || account.IsLockedOut(now) ||
            string.IsNullOrWhiteSpace(account.TotpReplacementRecoveryHandleHash) ||
            string.IsNullOrWhiteSpace(account.TotpSecretEncrypted) ||
            string.IsNullOrWhiteSpace(account.TotpReplacementSecretEncrypted) ||
            account.TotpReplacementExpiresAt is null || account.TotpReplacementExpiresAt <= now ||
            !passwordHasher.Verify(password, account.PasswordHash))
            return await RejectConfirmAsync(adminAccountId, now, cancellationToken);

        var suppliedHandleHash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(recoveryHandle));
        byte[] expectedHandleHash;
        try { expectedHandleHash = Convert.FromHexString(account.TotpReplacementRecoveryHandleHash); }
        catch (FormatException) { return await RejectConfirmAsync(adminAccountId, now, cancellationToken); }
        if (expectedHandleHash.Length != suppliedHandleHash.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedHandleHash, suppliedHandleHash))
            return await RejectConfirmAsync(adminAccountId, now, cancellationToken);

        var hasTotpProof = !string.IsNullOrWhiteSpace(currentTotpCode);
        var hasRecoveryProof = !string.IsNullOrWhiteSpace(recoveryCode);
        if (hasTotpProof == hasRecoveryProof) return await RejectConfirmAsync(adminAccountId, now, cancellationToken);

        long? acceptedNewStep;
        try
        {
            var pendingSecret = totpService.UnprotectSecret(account.TotpReplacementSecretEncrypted);
            acceptedNewStep = totpService.FindMatchingTimeStep(pendingSecret, newTotpCode, now);
        }
        catch (FormatException) { return await RejectConfirmAsync(adminAccountId, now, cancellationToken); }
        catch (ArgumentException) { return await RejectConfirmAsync(adminAccountId, now, cancellationToken); }
        catch (System.Security.Cryptography.CryptographicException) { return await RejectConfirmAsync(adminAccountId, now, cancellationToken); }
        if (acceptedNewStep is null) return await RejectConfirmAsync(adminAccountId, now, cancellationToken);

        long? acceptedCurrentStep = null;
        if (hasTotpProof)
        {
            try
            {
                var oldSecret = totpService.UnprotectSecret(account.TotpSecretEncrypted);
                acceptedCurrentStep = totpService.FindMatchingTimeStep(oldSecret, currentTotpCode!, now);
            }
            catch (FormatException) { return await RejectConfirmAsync(adminAccountId, now, cancellationToken); }
            catch (ArgumentException) { return await RejectConfirmAsync(adminAccountId, now, cancellationToken); }
            catch (System.Security.Cryptography.CryptographicException) { return await RejectConfirmAsync(adminAccountId, now, cancellationToken); }

            if (acceptedCurrentStep is null ||
                (account.LastTotpAcceptedStep is long lastAcceptedStep && acceptedCurrentStep.Value <= lastAcceptedStep) ||
                acceptedNewStep.Value <= acceptedCurrentStep.Value)
                return await RejectConfirmAsync(adminAccountId, now, cancellationToken);
        }

        if (account.LastTotpAcceptedStep is long lastStep && acceptedNewStep.Value <= lastStep)
            return await RejectConfirmAsync(adminAccountId, now, cancellationToken);

        var newRecoveryCodes = recoveryCodeGenerator.Generate(10);
        var recoveryEntities = newRecoveryCodes
            .Select(code => AdminRecoveryCode.Create(adminAccountId, recoveryCodeGenerator.Hash(code), now))
            .ToArray();

        var outcome = await identityTransaction.ExecuteAsync(
            async ct =>
            {
                if (hasRecoveryProof)
                {
                    var hash = recoveryCodeGenerator.Hash(recoveryCode!);
                    if (!await recoveryCodeRepository.TryConsumeAsync(adminAccountId, hash, now, ct))
                        return new ConfirmOutcome(null, true);
                    await auditRepository.AppendAsync(
                        SecurityAuditEvent.Create(now, "admin.recovery_code.consumed", adminAccountId,
                            null, "success", "admin"), ct);
                }
                else if (!await accountRepository.TryConsumeTotpStepAsync(
                             adminAccountId, acceptedCurrentStep!.Value, now, ct))
                {
                    return new ConfirmOutcome(null, true);
                }

                await accountRepository.ClearFailedSignInAttemptsAsync(adminAccountId, now, ct);
                account.ReplaceTotp(now, acceptedNewStep.Value);
                await accountRepository.SaveChangesAsync(ct);
                await recoveryCodeRepository.RevokeAllUnconsumedAsync(adminAccountId, now, ct);
                await recoveryCodeRepository.AddRangeAsync(recoveryEntities, ct);
                await sessionRepository.RevokeAllActiveAsync(adminAccountId, now, ct);
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.mfa.replaced", adminAccountId, null, "success", "admin"), ct);
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.recovery_codes.rotated", adminAccountId, null, "success", "admin"), ct);
                var session = await sessionService.CreateAsync(adminAccountId, deviceLabel, ct);
                if (session is null) return new ConfirmOutcome(null, false);

                var recoveryResultId = Guid.NewGuid();
                {
                    var resultExpiresAt = now.AddMinutes(5);
                    var payload = JsonSerializer.SerializeToUtf8Bytes(new AdminMfaRecoveryResultPayload(
                        session.SessionId, session.AdminAccountId, session.RefreshToken, session.ExpiresAt, newRecoveryCodes));
                    var encrypted = recoveryResultProtector.Encrypt(
                        recoveryResultId, adminAccountId, resultExpiresAt, payload);
                    var storedResult = EduPlatform.Domain.Identity.AdminMfaRecoveryResult.Create(
                        recoveryResultId, adminAccountId,
                        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recoveryHandle))),
                        encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag,
                        recoveryResultProtector.KeyId, now, resultExpiresAt);
                    await recoveryResultRepository.AddAsync(storedResult, ct);
                }

                return new ConfirmOutcome(session, false, recoveryResultId);
            },
            result => result.Session is not null,
            cancellationToken);

        if (outcome.Session is null)
        {
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.mfa.replacement.confirm.failed",
                    adminAccountId, null, "rejected", "admin"), cancellationToken);
            if (outcome.InvalidProof)
                return await RejectConfirmAsync(adminAccountId, now, cancellationToken);
            return null;
        }

        return new AdminMfaReplacementResult(outcome.Session, newRecoveryCodes);
    }
}

public sealed record AdminMfaReplacementResult(
    CreatedAdminSession Session,
    IReadOnlyList<string> RecoveryCodes);

public sealed record AdminMfaRecoveryResultPayload(
    Guid SessionId, Guid AdminAccountId, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt,
    IReadOnlyList<string> RecoveryCodes);
