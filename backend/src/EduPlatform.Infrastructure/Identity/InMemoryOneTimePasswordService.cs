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
    private const string DefaultPurpose = "default";

    private readonly ConcurrentDictionary<string, OtpEntry> _entries = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        RequestCodeAsync(phoneNumberE164, DefaultPurpose, cancellationToken);

    public async Task RequestCodeAsync(
        string phoneNumberE164,
        string purpose,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);
        ValidatePurpose(purpose);
        var key = EntryKey(phoneNumberE164, purpose);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (_entries.TryGetValue(key, out var existing) &&
                now - existing.CreatedAt < RequestCooldown)
            {
                throw new OtpRequestThrottledException();
            }

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            var entry = new OtpEntry(HashCode(phoneNumberE164, purpose, code), now, 0);
            _entries[key] = entry;

            try
            {
                await delivery.SendAsync(phoneNumberE164, code, cancellationToken);
            }
            catch
            {
                _entries.TryRemove(key, out _);
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<bool> VerifyCodeAsync(
        string phoneNumberE164,
        string code,
        CancellationToken cancellationToken) =>
        VerifyCodeAsync(phoneNumberE164, code, DefaultPurpose, cancellationToken);

    public async Task<bool> VerifyCodeAsync(
        string phoneNumberE164,
        string code,
        string purpose,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(phoneNumberE164) ||
            string.IsNullOrWhiteSpace(code) ||
            string.IsNullOrWhiteSpace(purpose) ||
            purpose.Length > 64)
        {
            return false;
        }

        var key = EntryKey(phoneNumberE164, purpose);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_entries.TryGetValue(key, out var entry))
                return false;

            var now = timeProvider.GetUtcNow();
            if (now >= entry.CreatedAt + CodeLifetime || entry.Attempts >= MaximumVerificationAttempts)
            {
                _entries.TryRemove(key, out _);
                return false;
            }

            var candidateHash = HashCode(phoneNumberE164, purpose, code);
            if (CryptographicOperations.FixedTimeEquals(entry.CodeHash, candidateHash))
            {
                _entries.TryRemove(key, out _);
                return true;
            }

            var updated = entry with { Attempts = entry.Attempts + 1 };
            if (updated.Attempts >= MaximumVerificationAttempts)
                _entries.TryRemove(key, out _);
            else
                _entries[key] = updated;

            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void ValidatePurpose(string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        if (purpose.Length > 64 || purpose.Any(character =>
            !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '-' and not '_'))
            throw new ArgumentException("OTP purpose must be a short ASCII identifier.", nameof(purpose));
    }

    private static string EntryKey(string phoneNumberE164, string purpose) => $"{phoneNumberE164}\0{purpose}";

    private static byte[] HashCode(string phoneNumberE164, string purpose, string code) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{phoneNumberE164}:{purpose}:{code}"));

    private sealed record OtpEntry(byte[] CodeHash, DateTimeOffset CreatedAt, int Attempts);
}
