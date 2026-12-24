using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>
/// Single-process OTP implementation intended for development and initial integration only.
/// Replace with a distributed store before production or multi-instance deployment.
/// </summary>
public sealed class InMemoryOneTimePasswordService(
    IOneTimePasswordDelivery delivery,
    TimeProvider timeProvider) : IOneTimePasswordService
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan RequestCooldown = TimeSpan.FromSeconds(60);
    private const int MaximumVerificationAttempts = 5;

    private readonly ConcurrentDictionary<string, OtpEntry> _entries = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (_entries.TryGetValue(phoneNumberE164, out var existing) &&
                now - existing.CreatedAt < RequestCooldown)
            {
                throw new InvalidOperationException("An OTP was requested recently. Please wait before requesting another.");
            }

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            var entry = new OtpEntry(HashCode(phoneNumberE164, code), now, 0);
            _entries[phoneNumberE164] = entry;

            try
            {
                await delivery.SendAsync(phoneNumberE164, code, cancellationToken);
            }
            catch
            {
                _entries.TryRemove(phoneNumberE164, out _);
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> VerifyCodeAsync(
        string phoneNumberE164,
        string code,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(phoneNumberE164) || string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_entries.TryGetValue(phoneNumberE164, out var entry))
            {
                return false;
            }

            var now = timeProvider.GetUtcNow();
            if (now >= entry.CreatedAt + CodeLifetime || entry.Attempts >= MaximumVerificationAttempts)
            {
                _entries.TryRemove(phoneNumberE164, out _);
                return false;
            }

            var candidateHash = HashCode(phoneNumberE164, code);
            if (CryptographicOperations.FixedTimeEquals(entry.CodeHash, candidateHash))
            {
                _entries.TryRemove(phoneNumberE164, out _);
                return true;
            }

            var updated = entry with { Attempts = entry.Attempts + 1 };
            if (updated.Attempts >= MaximumVerificationAttempts)
            {
                _entries.TryRemove(phoneNumberE164, out _);
            }
            else
            {
                _entries[phoneNumberE164] = updated;
            }

            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static byte[] HashCode(string phoneNumberE164, string code) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{phoneNumberE164}:{code}"));

    private sealed record OtpEntry(byte[] CodeHash, DateTimeOffset CreatedAt, int Attempts);
}
