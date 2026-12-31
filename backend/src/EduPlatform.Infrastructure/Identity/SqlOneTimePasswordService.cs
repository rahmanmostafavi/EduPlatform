using System.Data;
using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>SQL Server-backed, purpose-bound OTP service for multi-instance deployments.</summary>
public sealed class SqlOneTimePasswordService(EduPlatformDbContext dbContext, IOneTimePasswordDelivery delivery,
    TimeProvider timeProvider, byte[] hmacKey) : IOneTimePasswordService
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan RequestCooldown = TimeSpan.FromSeconds(60);
    private const string DefaultPurpose = "student.default";
    public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken) => RequestCodeAsync(phoneNumberE164, DefaultPurpose, cancellationToken);
    public async Task RequestCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken)
    {
        ValidateInput(phoneNumberE164, purpose); ValidateKey(hmacKey);
        var now = timeProvider.GetUtcNow(); var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6"); OtpChallenge challenge;
        await using (var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken))
        {
            var latest = await GetLatestLockedAsync(phoneNumberE164, purpose, cancellationToken);
            if (latest is not null && now < latest.NextRequestAllowedAt) throw new OtpRequestThrottledException();
            latest?.Invalidate();
            if (latest is not null) MarkCodeHashModified(latest);
            challenge = OtpChallenge.CreatePendingDelivery(phoneNumberE164, purpose, ComputeDigest(hmacKey, phoneNumberE164, purpose, code), now, now.Add(CodeLifetime), now.Add(RequestCooldown));
            if (latest is not null) dbContext.OtpChallenges.Update(latest);
            dbContext.OtpChallenges.Add(challenge); await dbContext.SaveChangesAsync(cancellationToken); await transaction.CommitAsync(cancellationToken);
        }
        try { await delivery.SendAsync(phoneNumberE164, code, cancellationToken); }
        catch { challenge.MarkDeliveryFailed(); MarkCodeHashModified(challenge); await dbContext.SaveChangesAsync(CancellationToken.None); throw; }
        challenge.ActivateAfterSuccessfulDelivery(timeProvider.GetUtcNow()); await dbContext.SaveChangesAsync(CancellationToken.None);
    }
    public async Task<bool> InvalidateCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken)
    {
        if (!IsValidInput(phoneNumberE164, purpose))
            return false;

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var challenge = await GetLatestLockedAsync(phoneNumberE164, purpose, cancellationToken);
        if (challenge is null ||
            challenge.Status is not OtpChallengeStatus.PendingDelivery and not OtpChallengeStatus.Active)
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        challenge.Invalidate();
        MarkCodeHashModified(challenge);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) => VerifyCodeAsync(phoneNumberE164, code, DefaultPurpose, cancellationToken);
    public async Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, string purpose, CancellationToken cancellationToken)
    {
        if (!IsValidInput(phoneNumberE164, purpose) || !IsValidCode(code)) return false;
        ValidateKey(hmacKey);
        await using var ownedTransaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken) : null;
        var challenge = await GetLatestActiveLockedAsync(phoneNumberE164, purpose, cancellationToken);
        if (challenge is null) { if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken); return false; }
        var now = timeProvider.GetUtcNow();
        if (now >= challenge.ExpiresAt) { challenge.Expire(now); MarkCodeHashModified(challenge); await dbContext.SaveChangesAsync(cancellationToken); if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken); return false; }
        if (!challenge.Matches(ComputeDigest(hmacKey, phoneNumberE164, purpose, code)))
        { challenge.RegisterFailedAttempt(); MarkCodeHashModified(challenge); await dbContext.SaveChangesAsync(cancellationToken); if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken); return false; }
        challenge.Consume(now); MarkCodeHashModified(challenge); await dbContext.SaveChangesAsync(cancellationToken); if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken); return true;
    }
    public async Task<bool> VerifyCodesAsync(string firstPhoneNumberE164, string firstCode, string secondPhoneNumberE164, string secondCode, string purpose, CancellationToken cancellationToken)
    {
        if (!IsValidInput(firstPhoneNumberE164, purpose) || !IsValidInput(secondPhoneNumberE164, purpose) || string.Equals(firstPhoneNumberE164, secondPhoneNumberE164, StringComparison.Ordinal) || !IsValidCode(firstCode) || !IsValidCode(secondCode)) return false;
        ValidateKey(hmacKey);
        await using var ownedTransaction = dbContext.Database.CurrentTransaction is null ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken) : null;
        var firstIsEarlier = string.CompareOrdinal(firstPhoneNumberE164, secondPhoneNumberE164) < 0;
        var earlier = await GetLatestActiveLockedAsync(firstIsEarlier ? firstPhoneNumberE164 : secondPhoneNumberE164, purpose, cancellationToken);
        var later = await GetLatestActiveLockedAsync(firstIsEarlier ? secondPhoneNumberE164 : firstPhoneNumberE164, purpose, cancellationToken);
        var first = firstIsEarlier ? earlier : later; var second = firstIsEarlier ? later : earlier;
        if (first is null || second is null) { if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken); return false; }
        var now = timeProvider.GetUtcNow();
        if (now >= first.ExpiresAt || now >= second.ExpiresAt)
        { if (now >= first.ExpiresAt) { first.Expire(now); MarkCodeHashModified(first); } if (now >= second.ExpiresAt) { second.Expire(now); MarkCodeHashModified(second); } await dbContext.SaveChangesAsync(cancellationToken); if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken); return false; }
        var firstMatches = first.Matches(ComputeDigest(hmacKey, firstPhoneNumberE164, purpose, firstCode));
        var secondMatches = second.Matches(ComputeDigest(hmacKey, secondPhoneNumberE164, purpose, secondCode));
        if (firstMatches && secondMatches) { first.Consume(now); second.Consume(now); MarkCodeHashModified(first); MarkCodeHashModified(second); await dbContext.SaveChangesAsync(cancellationToken); if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken); return true; }
        if (!firstMatches) { first.RegisterFailedAttempt(); MarkCodeHashModified(first); } if (!secondMatches) { second.RegisterFailedAttempt(); MarkCodeHashModified(second); }
        await dbContext.SaveChangesAsync(cancellationToken); if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken); return false;
    }
    private void MarkCodeHashModified(OtpChallenge challenge) =>
        dbContext.Entry(challenge).Property(value => value.CodeHash).IsModified = true;

    private Task<OtpChallenge?> GetLatestLockedAsync(string phone, string purpose, CancellationToken token) => dbContext.OtpChallenges.FromSqlInterpolated($@"SELECT TOP(1) * FROM [identity].[OtpChallenges] WITH (UPDLOCK, HOLDLOCK, INDEX([IX_OtpChallenges_PhoneNumberE164_Purpose_CreatedAt])) WHERE [PhoneNumberE164] = {phone} AND [Purpose] = {purpose} ORDER BY [CreatedAt] DESC").AsTracking().FirstOrDefaultAsync(token);
    private Task<OtpChallenge?> GetLatestActiveLockedAsync(string phone, string purpose, CancellationToken token) => dbContext.OtpChallenges.FromSqlInterpolated($@"SELECT TOP(1) * FROM [identity].[OtpChallenges] WITH (UPDLOCK, HOLDLOCK, INDEX([IX_OtpChallenges_PhoneNumberE164_Purpose_CreatedAt])) WHERE [PhoneNumberE164] = {phone} AND [Purpose] = {purpose} AND [Status] = {(int)OtpChallengeStatus.Active} ORDER BY [CreatedAt] DESC").AsTracking().FirstOrDefaultAsync(token);
    private static byte[] ComputeDigest(byte[] key, string phone, string purpose, string code) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"edup:otp:v1\n{phone}\n{purpose}\n{code}"));
    private static bool IsValidCode(string code) => !string.IsNullOrEmpty(code) && code.Length == 6 && code.All(character => character is >= '0' and <= '9');
    private static bool IsValidInput(string phone, string purpose) => !string.IsNullOrWhiteSpace(phone) && phone.Length <= 13 && !string.IsNullOrWhiteSpace(purpose) && purpose.Length <= OtpChallenge.MaximumPurposeLength && purpose.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
    private static void ValidateInput(string phone, string purpose) { if (!IsValidInput(phone, purpose)) throw new ArgumentException("Phone number or OTP purpose is invalid."); }
    private static void ValidateKey(byte[] key) { if (key is null || key.Length < 32) throw new InvalidOperationException("Identity:Otp:HmacKey must decode to at least 32 random bytes."); }
}
