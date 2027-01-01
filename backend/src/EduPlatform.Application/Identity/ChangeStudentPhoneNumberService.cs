using System.Text.RegularExpressions;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Persisted, request-scoped two-number OTP flow for changing a student's sign-in phone.</summary>
public sealed class ChangeStudentPhoneNumberService(
    IStudentAccountRepository accountRepository,
    IStudentPhoneChangeRequestRepository requestRepository,
    IOneTimePasswordService oneTimePasswordService,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan RequestLifetime = TimeSpan.FromMinutes(10);
    private static readonly Regex IranianMobilePattern = new("^\\+989\\d{9}$", RegexOptions.CultureInvariant);
    private static readonly Regex OtpPattern = new("^\\d{6}$", RegexOptions.CultureInvariant);

    public static string GetOtpPurpose(Guid requestId)
    {
        if (requestId == Guid.Empty)
            throw new ArgumentException("A phone-change request ID is required.", nameof(requestId));
        return $"student-phone-change-{requestId:N}";
    }

    public async Task<Guid?> RequestAsync(
        Guid accountId,
        Guid initiatingSessionId,
        string? deviceLabel,
        string newPhoneNumberE164,
        CancellationToken cancellationToken)
    {
        ValidateNewPhone(newPhoneNumberE164);
        var account = await accountRepository.GetByIdAsync(accountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active ||
            string.Equals(account.PhoneNumberE164, newPhoneNumberE164, StringComparison.Ordinal) ||
            await accountRepository.ExistsByPhoneNumberAsync(newPhoneNumberE164, cancellationToken))
            return null;

        var now = timeProvider.GetUtcNow();
        var request = StudentPhoneChangeRequest.Create(
            accountId, account.PhoneNumberE164, newPhoneNumberE164, initiatingSessionId,
            deviceLabel, now, now.Add(RequestLifetime));
        if (!await requestRepository.CreatePendingAsync(request, now, cancellationToken))
            return null;

        var purpose = GetOtpPurpose(request.Id);
        try
        {
            await oneTimePasswordService.RequestCodeAsync(request.CurrentPhoneNumberE164, purpose, cancellationToken);
            await oneTimePasswordService.RequestCodeAsync(request.NewPhoneNumberE164, purpose, cancellationToken);
            return request.Id;
        }
        catch
        {
            await TryInvalidatePairAsync(request, purpose);
            try
            {
                await requestRepository.CancelPendingAsync(
                    accountId, request.Id, timeProvider.GetUtcNow(), CancellationToken.None);
            }
            catch
            {
                // Preserve the delivery failure. The short-lived request also expires server-side.
            }
            throw;
        }
    }

    public Task<StudentPhoneChangeRequest?> GetPendingAsync(
        Guid accountId, Guid requestId, CancellationToken cancellationToken) =>
        requestRepository.GetPendingAsync(accountId, requestId, timeProvider.GetUtcNow(), cancellationToken);

    public Task<StudentPhoneChangeRequest?> GetLatestPendingAsync(
        Guid accountId, CancellationToken cancellationToken) =>
        requestRepository.GetLatestPendingAsync(accountId, timeProvider.GetUtcNow(), cancellationToken);

    public async Task<bool> CancelAsync(
        Guid accountId, Guid requestId, CancellationToken cancellationToken)
    {
        var pending = await requestRepository.GetPendingAsync(
            accountId, requestId, timeProvider.GetUtcNow(), cancellationToken);
        if (pending is null)
            return false;

        var cancelled = await requestRepository.CancelPendingAsync(
            accountId, requestId, timeProvider.GetUtcNow(), cancellationToken);
        if (cancelled)
            await TryInvalidatePairAsync(pending, GetOtpPurpose(pending.Id));
        return cancelled;
    }

    public Task<bool> ConfirmAsync(
        Guid accountId,
        Guid requestId,
        string currentPhoneCode,
        string newPhoneCode,
        CancellationToken cancellationToken)
    {
        if (requestId == Guid.Empty || !IsValidCode(currentPhoneCode) || !IsValidCode(newPhoneCode))
            return Task.FromResult(false);

        return requestRepository.CompleteAsync(
            accountId,
            requestId,
            timeProvider.GetUtcNow(),
            (request, token) => oneTimePasswordService.VerifyCodesAsync(
                request.CurrentPhoneNumberE164,
                currentPhoneCode,
                request.NewPhoneNumberE164,
                newPhoneCode,
                GetOtpPurpose(request.Id),
                token),
            cancellationToken);
    }

    private async Task TryInvalidatePairAsync(StudentPhoneChangeRequest request, string purpose)
    {
        foreach (var phone in new[] { request.CurrentPhoneNumberE164, request.NewPhoneNumberE164 })
        {
            try
            {
                await oneTimePasswordService.InvalidateCodeAsync(phone, purpose, CancellationToken.None);
            }
            catch
            {
                // Both codes are still request-scoped and cannot authorize another request.
            }
        }
    }

    private static void ValidateNewPhone(string phoneNumberE164)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);
        if (!IsValidPhone(phoneNumberE164))
            throw new ArgumentException("Enter a valid Iranian mobile number in E.164 format.", nameof(phoneNumberE164));
    }

    private static bool IsValidPhone(string? value) =>
        !string.IsNullOrWhiteSpace(value) && IranianMobilePattern.IsMatch(value);

    private static bool IsValidCode(string? value) =>
        !string.IsNullOrWhiteSpace(value) && OtpPattern.IsMatch(value);
}
