using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Executes administrator identity operations atomically using a serializable SQL transaction.</summary>
public sealed class AdminIdentityTransaction(EduPlatformDbContext dbContext) : IAdminIdentityTransaction, IIdentityTransaction
{
    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        Func<T, bool> shouldCommit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(shouldCommit);

        // Nested identity services participate in the caller's transaction. The outermost
        // operation alone decides whether the shared transaction commits or rolls back.
        if (dbContext.Database.CurrentTransaction is not null)
            return await operation(cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var result = await operation(cancellationToken);
        if (shouldCommit(result))
        {
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            await transaction.RollbackAsync(cancellationToken);
        }

        return result;
    }
}
