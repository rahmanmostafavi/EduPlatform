using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class TeacherAccountRepository(EduPlatformDbContext dbContext) : ITeacherAccountRepository
{
    public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        dbContext.TeacherAccounts.AnyAsync(x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);

    public async Task AddAsync(TeacherAccount account, CancellationToken cancellationToken)
    {
        await dbContext.TeacherAccounts.AddAsync(account, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        {
            throw new DuplicateTeacherPhoneException();
        }
    }

    public Task<TeacherAccount?> GetByIdAsync(Guid teacherProfileId, CancellationToken cancellationToken) =>
        dbContext.TeacherAccounts.SingleOrDefaultAsync(x => x.Id == teacherProfileId, cancellationToken);

    public Task<TeacherAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        dbContext.TeacherAccounts.SingleOrDefaultAsync(x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
