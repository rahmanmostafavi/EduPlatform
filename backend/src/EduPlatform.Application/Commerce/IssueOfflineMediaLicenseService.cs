using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Commerce;

namespace EduPlatform.Application.Commerce;

public interface IOfflineMediaLicenseRepository
{
    Task<bool> IssueOrRenewAsync(OfflineMediaLicense license, int maximumActiveDevices,
        DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed record OfflineMediaLicenseGrant(Guid LicenseId, string LicenseToken,
    string DeviceId, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt);

/// <summary>Issues a grant only after proof of possession of an Android Keystore EC key.</summary>
public sealed class IssueOfflineMediaLicenseService(
    IOfflineMediaLicenseRepository repository, TimeProvider timeProvider)
{
    public const int MaximumActiveDevices = 2;
    private static readonly TimeSpan ProofClockSkew = TimeSpan.FromMinutes(5);

    public async Task<OfflineMediaLicenseGrant?> IssueOrRenewAsync(Guid studentAccountId,
        Guid entitlementId, string publicKeyBase64, string nonceBase64, long proofTimestampUnixMs,
        string signatureBase64, CancellationToken cancellationToken)
    {
        if (studentAccountId == Guid.Empty) throw new ArgumentException("Student account is required.", nameof(studentAccountId));
        if (entitlementId == Guid.Empty) throw new ArgumentException("Course entitlement is required.", nameof(entitlementId));

        byte[] publicKey;
        byte[] nonce;
        byte[] signature;
        try
        {
            publicKey = Convert.FromBase64String(publicKeyBase64);
            nonce = Convert.FromBase64String(nonceBase64);
            signature = Convert.FromBase64String(signatureBase64);
        }
        catch (FormatException) { throw new ArgumentException("Device proof fields must be valid base64."); }

        if (publicKey.Length is < 64 or > 512 || nonce.Length != 32 || signature.Length is < 64 or > 80)
            throw new ArgumentException("Device proof has invalid field lengths.");

        var now = timeProvider.GetUtcNow();
        DateTimeOffset proofTime;
        try { proofTime = DateTimeOffset.FromUnixTimeMilliseconds(proofTimestampUnixMs); }
        catch (ArgumentOutOfRangeException) { throw new ArgumentException("Device proof timestamp is invalid."); }
        if ((now - proofTime).Duration() > ProofClockSkew)
            throw new ArgumentException("Device proof has expired.");

        var deviceId = Convert.ToHexString(SHA256.HashData(publicKey));
        var canonical = string.Join("\n", "EduPlatform.OfflineLicense.v1",
            studentAccountId.ToString("D"), entitlementId.ToString("D"), deviceId,
            nonceBase64, proofTimestampUnixMs.ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var verifier = ECDsa.Create();
        try
        {
            verifier.ImportSubjectPublicKeyInfo(publicKey, out var bytesRead);
            if (bytesRead != publicKey.Length || verifier.KeySize != 256 ||
                !verifier.VerifyData(Encoding.UTF8.GetBytes(canonical), signature,
                    HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
                throw new ArgumentException("Device proof signature is invalid.");
        }
        catch (CryptographicException)
        {
            throw new ArgumentException("Device public key or signature is invalid.");
        }

        var nonceHash = Convert.ToHexString(SHA256.HashData(nonce));
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToBase64String(tokenBytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var issuedAt = now;
        var license = OfflineMediaLicense.Issue(entitlementId, studentAccountId, deviceId,
            Convert.ToBase64String(publicKey), nonceHash, tokenHash, issuedAt,
            issuedAt.AddDays(OfflineMediaLicense.MaximumValidityDays));

        bool issued;
        try
        {
            issued = await repository.IssueOrRenewAsync(license, MaximumActiveDevices, now, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(tokenBytes);
            CryptographicOperations.ZeroMemory(nonce);
            CryptographicOperations.ZeroMemory(signature);
        }

        return issued ? new OfflineMediaLicenseGrant(license.Id, token, deviceId, issuedAt, license.ExpiresAt) : null;
    }
}
