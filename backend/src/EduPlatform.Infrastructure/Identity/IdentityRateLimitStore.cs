using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>
/// SQL Server-backed atomic multi-bucket identity rate limiter.
/// Raw partition keys are used only to derive HMAC digests and are never sent to SQL Server.
/// </summary>
public interface IIdentityRateLimitStore
{
    Task<bool> TryConsumeAsync(
        IReadOnlyCollection<IdentityRateLimitBucket> buckets,
        CancellationToken cancellationToken);
}

/// <summary>One code-owned rate-limit bucket; PartitionKey must never be logged.</summary>
public sealed record IdentityRateLimitBucket(
    string PolicyId,
    string PartitionKey,
    int WindowSeconds,
    int PermitLimit);

public sealed class IdentityRateLimitStore(IConfiguration configuration) : IIdentityRateLimitStore
{
    private const string HmacKeyPath = "IdentityRateLimiting:HmacKey";
    private const int CommandTimeoutSeconds = 5;
    private static readonly Regex PolicyPattern = new(
        @"\A[a-zA-Z0-9._:-]{1,80}\z",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public async Task<bool> TryConsumeAsync(
        IReadOnlyCollection<IdentityRateLimitBucket> buckets,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        if (buckets.Count is < 1 or > 8)
            throw new ArgumentOutOfRangeException(nameof(buckets), "Between one and eight rate-limit buckets are required.");

        var connectionString = configuration.GetConnectionString("EduPlatform");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("The shared identity rate-limit database is not configured.");

        foreach (var bucket in buckets)
            ValidateBucket(bucket);

        var hmacKey = ReadHmacKey();
        try
        {
            var payload = buckets.Select(bucket =>
            {
                var digestInput = Encoding.UTF8.GetBytes(
                    $"eduplatform-identity-rate-limit:v1:{bucket.PolicyId}:{bucket.PartitionKey}");
                try
                {
                    var digest = HMACSHA256.HashData(hmacKey, digestInput);
                    try
                    {
                        return new SqlBucket(
                            bucket.PolicyId,
                            Convert.ToHexString(digest),
                            bucket.WindowSeconds,
                            bucket.PermitLimit);
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(digest);
                    }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(digestInput);
                }
            }).ToArray();

            var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = "[identity].[ConsumeRateLimitBuckets]";
            command.CommandType = CommandType.StoredProcedure;
            command.CommandTimeout = CommandTimeoutSeconds;
            command.Parameters.Add(new SqlParameter("@BucketsJson", SqlDbType.NVarChar, 4000)
            {
                Value = json
            });
            command.Parameters.Add(new SqlParameter("@NowUtc", SqlDbType.DateTime2)
            {
                Value = DateTime.UtcNow
            });
            var allowed = new SqlParameter("@Allowed", SqlDbType.Bit)
            {
                Direction = ParameterDirection.Output
            };
            command.Parameters.Add(allowed);

            await command.ExecuteNonQueryAsync(cancellationToken);
            return allowed.Value is bool result && result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hmacKey);
        }
    }

    private byte[] ReadHmacKey()
    {
        var encoded = configuration[HmacKeyPath];
        if (string.IsNullOrWhiteSpace(encoded))
            throw new InvalidOperationException($"{HmacKeyPath} is required for distributed identity rate limiting.");

        byte[] key;
        try
        {
            key = Convert.FromBase64String(encoded);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException($"{HmacKeyPath} must be a base64-encoded secret.", exception);
        }

        if (key.Length < 32)
        {
            CryptographicOperations.ZeroMemory(key);
            throw new InvalidOperationException($"{HmacKeyPath} must decode to at least 32 bytes.");
        }

        return key;
    }

    private static void ValidateBucket(IdentityRateLimitBucket bucket)
    {
        ArgumentNullException.ThrowIfNull(bucket);
        if (string.IsNullOrWhiteSpace(bucket.PolicyId) || !PolicyPattern.IsMatch(bucket.PolicyId))
            throw new ArgumentException("A valid code-owned rate-limit policy identifier is required.", nameof(bucket));
        if (string.IsNullOrEmpty(bucket.PartitionKey) || bucket.PartitionKey.Length > 512)
            throw new ArgumentException("A non-empty bounded partition key is required.", nameof(bucket));
        if (bucket.WindowSeconds is < 1 or > 86400)
            throw new ArgumentOutOfRangeException(nameof(bucket), "Window must be between 1 and 86400 seconds.");
        if (bucket.PermitLimit is < 1 or > 1_000_000)
            throw new ArgumentOutOfRangeException(nameof(bucket), "Permit limit must be between 1 and 1000000.");
    }

    private sealed record SqlBucket(
        string PolicyId,
        string DigestHex,
        int WindowSeconds,
        int PermitLimit);
}
