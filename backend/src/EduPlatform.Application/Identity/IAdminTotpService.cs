namespace EduPlatform.Application.Identity;

public interface IAdminTotpService
{
    string GenerateSecret();
    string ProtectSecret(string secret);
    string UnprotectSecret(string encryptedSecret);
    bool VerifyCode(string secret, string code, DateTimeOffset now);
    string CreateProvisioningUri(string issuer, string accountName, string secret);
}
