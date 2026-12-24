namespace EduPlatform.Application.Commerce;

/// <summary>
/// Resolves only configured payment providers. Implementations must not dynamically load
/// provider implementations based on untrusted callback input.
/// </summary>
public interface IPaymentGatewayResolver
{
    IPaymentGateway Resolve(string providerCode);
}
