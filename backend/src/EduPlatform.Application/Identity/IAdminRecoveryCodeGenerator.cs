namespace EduPlatform.Application.Identity;

public interface IAdminRecoveryCodeGenerator
{
    IReadOnlyList<string> Generate(int count);
    string Hash(string recoveryCode);
}
