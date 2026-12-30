using System.Security.Cryptography;
using EduPlatform.Application.Identity;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Generates high-entropy one-time recovery codes and stores only SHA-256 hashes.</summary>
public sealed class AdminRecoveryCodeGenerator : IAdminRecoveryCodeGenerator
{
    public IReadOnlyList<string> Generate(int count)
    {
        if (count is < 1 or > 20) throw new ArgumentOutOfRangeException(nameof(count));
        return Enumerable.Range(0, count)
            .Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(10)))
            .ToArray();
    }

    public string Hash(string recoveryCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryCode);
        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(recoveryCode.Trim().ToUpperInvariant())));
    }
}
