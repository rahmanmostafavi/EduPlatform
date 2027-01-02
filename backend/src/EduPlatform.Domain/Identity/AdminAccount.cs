using System.Text.RegularExpressions;

namespace EduPlatform.Domain.Identity;

/// <summary>Administrator identity, isolated from student and teacher accounts.</summary>
public sealed class AdminAccount
{
    private static readonly Regex UsernamePattern = new("^[A-Za-z0-9][A-Za-z0-9._-]{2,63}$", RegexOptions.CultureInvariant);

    private AdminAccount() { }

    private AdminAccount(Guid id, string username, string normalizedUsername, string passwordHash, DateTimeOffset now)
    {
        Id = id;
        Username = username;
        NormalizedUsername = normalizedUsername;
        PasswordHash = passwordHash;
        Status = AdminAccountStatus.PendingMfaEnrollment;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string NormalizedUsername { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public AdminAccountStatus Status { get; private set; }
    public string? TotpSecretEncrypted { get; private set; }
    public DateTimeOffset? TotpEnabledAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long? LastTotpAcceptedStep { get; private set; }
    public string? TotpReplacementSecretEncrypted { get; private set; }
    public DateTimeOffset? TotpReplacementExpiresAt { get; private set; }
    public string? TotpReplacementRecoveryHandleHash { get; private set; }
    public int FailedSignInAttempts { get; private set; }
    public DateTimeOffset? LockedOutUntil { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool IsLockedOut(DateTimeOffset now) => LockedOutUntil is DateTimeOffset until && until > now;

    public static AdminAccount Create(string username, string passwordHash, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        var trimmed = username.Trim();
        if (!UsernamePattern.IsMatch(trimmed))
            throw new ArgumentException("Username must be 3-64 characters and contain only letters, digits, dot, underscore, or hyphen.", nameof(username));
        if (passwordHash.Length > 512)
            throw new ArgumentOutOfRangeException(nameof(passwordHash));
        return new AdminAccount(Guid.NewGuid(), trimmed, trimmed.ToUpperInvariant(), passwordHash, now);
    }

    public void SetPendingTotpSecret(string encryptedSecret, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedSecret);
        if (Status != AdminAccountStatus.PendingMfaEnrollment)
            throw new InvalidOperationException("Only administrators pending MFA enrollment can set an enrollment secret.");
        TotpSecretEncrypted = encryptedSecret;
        UpdatedAt = now;
    }

    public void EnableTotp(DateTimeOffset now, long? acceptedTimeStep = null)
    {
        if (Status != AdminAccountStatus.PendingMfaEnrollment || string.IsNullOrWhiteSpace(TotpSecretEncrypted))
            throw new InvalidOperationException("A verified pending TOTP secret is required to activate the administrator.");
        if (acceptedTimeStep is < 0)
            throw new ArgumentOutOfRangeException(nameof(acceptedTimeStep));
        TotpEnabledAt = now;
        LastTotpAcceptedStep = acceptedTimeStep;
        Status = AdminAccountStatus.Active;
        UpdatedAt = now;
    }

    public void SetPendingTotpReplacement(string encryptedSecret, DateTimeOffset expiresAt, DateTimeOffset now, string? recoveryHandleHash = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedSecret);
        if (Status != AdminAccountStatus.Active || string.IsNullOrWhiteSpace(TotpSecretEncrypted))
            throw new InvalidOperationException("Only an active administrator with enrolled TOTP can start replacement.");
        if (encryptedSecret.Length > 512 || expiresAt <= now)
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        if (recoveryHandleHash is not null &&
            (recoveryHandleHash.Length != 64 || !Regex.IsMatch(recoveryHandleHash, "^[A-Fa-f0-9]{64}$", RegexOptions.CultureInvariant)))
            throw new ArgumentException("Recovery handle hash must be a 32-byte hexadecimal SHA-256 value.", nameof(recoveryHandleHash));
        TotpReplacementSecretEncrypted = encryptedSecret;
        TotpReplacementExpiresAt = expiresAt;
        TotpReplacementRecoveryHandleHash = recoveryHandleHash;
        UpdatedAt = now;
    }

    public void ReplaceTotp(DateTimeOffset now, long acceptedTimeStep)
    {
        if (Status != AdminAccountStatus.Active || string.IsNullOrWhiteSpace(TotpSecretEncrypted) ||
            string.IsNullOrWhiteSpace(TotpReplacementSecretEncrypted) ||
            TotpReplacementExpiresAt is not DateTimeOffset expiresAt || expiresAt <= now)
            throw new InvalidOperationException("A valid pending TOTP replacement is required.");
        if (acceptedTimeStep < 0) throw new ArgumentOutOfRangeException(nameof(acceptedTimeStep));
        if (LastTotpAcceptedStep is long lastAcceptedStep && acceptedTimeStep <= lastAcceptedStep)
            throw new InvalidOperationException("The replacement TOTP step must be newer than the last accepted step.");
        TotpSecretEncrypted = TotpReplacementSecretEncrypted;
        TotpReplacementSecretEncrypted = null;
        TotpReplacementExpiresAt = null;
        TotpReplacementRecoveryHandleHash = null;
        TotpEnabledAt = now;
        LastTotpAcceptedStep = acceptedTimeStep;
        UpdatedAt = now;
    }

    public void Suspend(DateTimeOffset now)
    {
        if (Status == AdminAccountStatus.Disabled)
            throw new InvalidOperationException("A disabled administrator cannot be suspended.");
        Status = AdminAccountStatus.Suspended;
        UpdatedAt = now;
    }

    public void Disable(DateTimeOffset now)
    {
        Status = AdminAccountStatus.Disabled;
        UpdatedAt = now;
    }
}
