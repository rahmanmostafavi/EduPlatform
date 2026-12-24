using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Non-sensitive result returned after a student registration request.</summary>
public sealed record StudentRegistrationResult(Guid AccountId, StudentAccountStatus Status);
