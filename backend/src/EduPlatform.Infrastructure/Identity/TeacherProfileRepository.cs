using EduPlatform.Application.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class TeacherProfileRepository(EduPlatformDbContext dbContext) : ITeacherProfileRepository, ITeacherProfileManagementRepository
{
    public Task<TeacherPublicProfile?> GetPublicProfileAsync(Guid teacherId, CancellationToken cancellationToken) =>
        dbContext.TeacherProfiles
            .AsNoTracking()
            .Where(profile => profile.Id == teacherId && profile.IsPubliclyVisible && profile.DisplayName != null)
            .Select(profile => new TeacherPublicProfile(
                profile.Id,
                profile.DisplayName!,
                profile.Bio,
                profile.AvatarReference))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<EduPlatform.Domain.Identity.TeacherProfile?> GetByIdAsync(Guid teacherId, CancellationToken cancellationToken) =>
        dbContext.TeacherProfiles.SingleOrDefaultAsync(profile => profile.Id == teacherId, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
