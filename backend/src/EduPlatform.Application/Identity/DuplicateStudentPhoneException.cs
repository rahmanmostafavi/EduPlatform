namespace EduPlatform.Application.Identity;

public sealed class DuplicateStudentPhoneException : Exception
{
    public DuplicateStudentPhoneException() : base("A student account already exists for this phone number.") { }
}
