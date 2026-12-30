namespace EduPlatform.Application.Identity;

public sealed record TeacherPublicProfile(
    Guid TeacherId,
    string DisplayName,
    string? Bio,
    string? AvatarReference);

public interface ITeacherProfileRepository
{
    Task<TeacherPublicProfile?> GetPublicProfileAsync(Guid teacherId, CancellationToken cancellationToken);
}

public sealed class GetPublicTeacherProfileService(ITeacherProfileRepository repository)
{
    public Task<TeacherPublicProfile?> GetAsync(Guid teacherId, CancellationToken cancellationToken)
    {
        if (teacherId == Guid.Empty)
            throw new ArgumentException("A teacher identifier is required.", nameof(teacherId));

        return repository.GetPublicProfileAsync(teacherId, cancellationToken);
    }
}
