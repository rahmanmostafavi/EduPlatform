using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Commerce;

namespace EduPlatform.Application.Commerce;

public interface IOfflineMediaLicenseRepository
{
    Task<bool> IssueOrRenewAsync(
        OfflineMediaLicense license,
        int maximumActiveDevices,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}

public sealed record OfflineMediaLicenseGrant(
    Guid LicenseId,
    string LicenseToken,
    string DeviceId,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt);

/// <summary>Issues device-bound offline licenses only for currently owned course entitlements.</summary>
public sealed class IssueOfflineMediaLicenseService(
    IOfflineMediaLicenseRepository repository,
    TimeProvider timeProvider)
{
    public const int MaximumActiveDevices = 2;
    private const int LicenseLifetimeDays = OfflineMediaLicense.MaximumValidityDays;

    public async Task<OfflineMediaLicenseGrant?> IssueOrRenewAsync(
        Guid studentAccountId,
        Guid entitlementId,
        string deviceId,
        CancellationToken cancellationToken)
    {
        if (studentAccountId == Guid.Empty) throw new ArgumentException("Student account is required.", nameof(studentAccountId));
        if (entitlementId == Guid.Empty) throw new ArgumentException("Course entitlement is required.", nameof(entitlementId));
        if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 128)
            throw new ArgumentException("A bounded device identifier is required.", nameof(deviceId));

        var now = timeProvider.GetUtcNow();
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToBase64String(tokenBytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var license = OfflineMediaLicense.Issue(
            entitlementId, studentAccountId, deviceId, hash, now, now.AddDays(LicenseLifetimeDays));

        bool issued;
        try
        {
            issued = await repository.IssueOrRenewAsync(
                license, MaximumActiveDevices, now, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(tokenBytes);
        }

        return issued
            ? new OfflineMediaLicenseGrant(license.Id, token, deviceId, now, license.ExpiresAt)
            : null;
    }
}
