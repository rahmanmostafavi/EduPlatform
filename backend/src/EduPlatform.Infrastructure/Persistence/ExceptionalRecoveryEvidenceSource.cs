using System.Data;
using EduPlatform.Application.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>
/// Reads a privacy-minimized, account-scoped recovery snapshot under one SQL Server
/// serializable transaction. It never mutates source records or returns credential material.
/// </summary>
public sealed class ExceptionalRecoveryEvidenceSource(EduPlatformDbContext dbContext)
    : IExceptionalRecoveryEvidenceSource
{
    public async Task<ExceptionalRecoverySourceSnapshot?> ReadForCaseAsync(
        Guid caseId, CancellationToken cancellationToken)
    {
        if (caseId == Guid.Empty)
            throw new ArgumentException("Recovery case ID is required.", nameof(caseId));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var recoveryCase = await dbContext.ExceptionalRecoveryCases.AsNoTracking()
            .Where(item => item.Id == caseId)
            .Select(item => new { item.Id, item.StudentAccountId })
            .SingleOrDefaultAsync(cancellationToken);

        if (recoveryCase is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var studentAccountId = recoveryCase.StudentAccountId;
        var purchases = await dbContext.CoursePurchases.AsNoTracking()
            .Where(item => item.StudentAccountId == studentAccountId)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new RecoveryPurchaseSource(
                item.Id, item.CourseId, item.CourseVersionId, item.CreatedAt, item.CompletedAt,
                item.CurrencyCode, item.ListPriceAmount, item.DiscountAmount, item.AmountDue,
                item.Status, item.PaymentProviderCode, item.ProviderTransactionReference,
                item.GatewayFeeAmount, item.TeacherRevenueShareBasisPoints))
            .ToListAsync(cancellationToken);

        // Correlated EXISTS avoids materializing an unbounded purchase-ID list and
        // avoids SQL Server's 2,100-parameter limit for large student accounts.
        var attempts = await dbContext.PaymentAttempts.AsNoTracking()
            .Where(item => dbContext.CoursePurchases.Any(purchase =>
                purchase.Id == item.CoursePurchaseId && purchase.StudentAccountId == studentAccountId))
            .OrderBy(item => item.CreatedAt)
            .Select(item => new RecoveryPaymentAttemptSource(
                item.Id, item.CoursePurchaseId, item.ProviderCode, item.ProviderPaymentReference,
                item.Status, item.CreatedAt, item.ExpiresAt, item.InitiatedAt, item.SucceededAt,
                item.InquiryCount, item.LastInquiryAt, item.LastInquiryOutcome))
            .ToListAsync(cancellationToken);

        var ledger = await dbContext.CourseRevenueLedgerTransactions.AsNoTracking()
            .Where(item => dbContext.CoursePurchases.Any(purchase =>
                purchase.Id == item.CoursePurchaseId && purchase.StudentAccountId == studentAccountId))
            .OrderBy(item => item.PostedAt)
            .Select(item => new RecoveryRevenueLedgerSource(
                item.Id, item.CoursePurchaseId, item.SourceReference, item.CurrencyCode,
                item.GrossAmount, item.GatewayFeeAmount, item.NetAmount, item.PostedAt,
                item.Lines.OrderBy(line => line.LineNumber)
                    .Select(line => new RecoveryRevenueLedgerLineSource(
                        line.LineNumber, line.AccountCode, line.Direction, line.Amount))
                    .ToList()))
            .ToListAsync(cancellationToken);

        var sessions = await dbContext.StudentSessions.AsNoTracking()
            .Where(item => item.StudentAccountId == studentAccountId)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new RecoverySessionSource(
                item.Id, item.CreatedAt, item.LastActivityAt, item.RefreshTokenExpiresAt,
                item.RevokedAt, item.DeviceLabel != null))
            .ToListAsync(cancellationToken);

        var securityEvents = await dbContext.SecurityAuditEvents.AsNoTracking()
            .Where(item => item.AccountId == studentAccountId)
            .OrderBy(item => item.OccurredAt)
            .Select(item => new RecoverySecurityEventSource(
                item.Id, item.OccurredAt, item.EventType, item.Outcome))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new ExceptionalRecoverySourceSnapshot(
            recoveryCase.Id, studentAccountId, purchases, attempts, ledger, sessions, securityEvents);
    }
}
