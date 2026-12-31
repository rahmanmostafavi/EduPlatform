namespace EduPlatform.Application.Identity;

public sealed class DuplicateTeacherPhoneException()
    : Exception("A teacher account already exists for this phone number.");
