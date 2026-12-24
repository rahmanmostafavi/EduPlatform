using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class StudentAccountRepository(EduPlatformDbContext dbContext) : IStudentAccountRepository
{
    public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        dbContext.StudentAccounts.AnyAsync(x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);

    public async Task AddAsync(StudentAccount account, CancellationToken cancellationToken)
    {
        await dbContext.StudentAccounts.AddAsync(account, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        {
            throw new DuplicateStudentPhoneException();
        }
    }

    public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        dbContext.StudentAccounts.SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken);

    public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        dbContext.StudentAccounts.SingleOrDefaultAsync(x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);

    public async Task UpdateAsync(StudentAccount account, CancellationToken cancellationToken)
    {
        dbContext.Entry(account).State = EntityState.Modified;
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
