using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Allows only an active teacher account to update its matching profile.</summary>
public sealed class UpdateTeacherProfileService(
    ITeacherAccountRepository accountRepository,
    ITeacherProfileManagementRepository profileRepository,
    TimeProvider timeProvider)
{
    public async Task<TeacherPublicProfile?> UpdateAsync(
        Guid authenticatedTeacherId,
        string displayName,
        string? bio,
        string? avatarReference,
        bool isPubliclyVisible,
        CancellationToken cancellationToken)
    {
        if (authenticatedTeacherId == Guid.Empty)
            throw new ArgumentException("Authenticated teacher identity is required.", nameof(authenticatedTeacherId));

        var account = await accountRepository.GetByIdAsync(authenticatedTeacherId, cancellationToken);
        if (account is null || account.Status != TeacherAccountStatus.Active)
            return null;

        var profile = await profileRepository.GetByIdAsync(authenticatedTeacherId, cancellationToken);
        if (profile is null)
            return null;

        profile.UpdatePublicDetails(displayName, bio, avatarReference, timeProvider.GetUtcNow());
        profile.SetPublicVisibility(isPubliclyVisible, timeProvider.GetUtcNow());
        await profileRepository.SaveChangesAsync(cancellationToken);

        return new TeacherPublicProfile(profile.Id, profile.DisplayName!, profile.Bio, profile.AvatarReference);
    }
}
