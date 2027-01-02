using System.Security.Claims;
using EduPlatform.Application.Commerce;
using EduPlatform.Api.Identity;

namespace EduPlatform.Api.Payments;

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/payments").WithTags("Payments");

        group.MapPost("/attempts", async Task<IResult> (
            StartCoursePaymentRequest request,
            HttpContext httpContext,
            IConfiguration configuration,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var services = httpContext.RequestServices;
            if (services.GetService<IPaymentAttemptRepository>() is null ||
                services.GetService<IPaymentGatewayResolver>() is null ||
                services.GetService<StartCoursePaymentService>() is null)
            {
                return Results.Problem(
                    title: "Payment initiation is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            if (httpContext.User.Identity?.IsAuthenticated != true ||
                !string.Equals(httpContext.User.FindFirst("account_type")?.Value, "student", StringComparison.Ordinal))
                return Results.Unauthorized();

            var subject = httpContext.User.FindFirst("sub")?.Value ??
                httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(subject, out var studentAccountId) || studentAccountId == Guid.Empty ||
                !Guid.TryParse(httpContext.User.FindFirst("sid")?.Value, out var sessionId) || sessionId == Guid.Empty)
                return Results.Unauthorized();

            // JwtBearer OnTokenValidated performs the DB-backed student account/session
            // validation centrally for every request carrying a student access token.

            var callbackBaseUrl = configuration["Payments:CallbackBaseUrl"];
            if (!Uri.TryCreate(callbackBaseUrl, UriKind.Absolute, out var callbackBaseUri) ||
                callbackBaseUri.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(callbackBaseUri.UserInfo) ||
                !string.IsNullOrEmpty(callbackBaseUri.Query) ||
                !string.IsNullOrEmpty(callbackBaseUri.Fragment))
            {
                return Results.Problem(
                    title: "Payment callback base URL is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            try
            {
                var result = await services.GetRequiredService<StartCoursePaymentService>()
                    .StartAsync(
                        studentAccountId,
                        request.PurchaseId,
                        request.ProviderCode,
                        request.IdempotencyKey,
                        callbackBaseUri,
                        cancellationToken);
                return Results.Ok(result);
            }
            catch (KeyNotFoundException)
            {
                return Results.Problem(
                    title: "The requested payment provider is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (PaymentGatewayRejectedException)
            {
                return Results.Problem(
                    title: "The payment provider rejected checkout creation.",
                    statusCode: StatusCodes.Status502BadGateway);
            }
            catch (TimeoutException)
            {
                return Results.Problem(
                    title: "Payment initiation result is uncertain. Retry with the same idempotency key.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (ArgumentException exception)
            {
                return Results.Problem(
                    title: "Invalid payment request.",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status400BadRequest);
            }
            catch (InvalidOperationException exception)
            {
                return Results.Problem(
                    title: "Payment request conflicts with the current purchase state.",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status409Conflict);
            }
            catch (Exception exception)
            {
                loggerFactory.CreateLogger("EduPlatform.Api.Payments.PaymentEndpoints")
                    .LogError(exception, "Payment initiation failed.");
                return Results.Problem(
                    title: "Payment initiation could not be completed.",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        }).RequireAuthorization(policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim("account_type", "student"))
            .AddEndpointFilter(new DistributedIdentityRateLimitFilter(
                IdentityRateLimitDescriptors.StudentSubject("payment.start")));

        group.MapPost("/attempts/{attemptId:guid}/confirm", async Task<IResult> (
            Guid attemptId,
            PaymentCallbackRequest request,
            HttpContext httpContext,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            if (attemptId == Guid.Empty || !PaymentCallbackPayloadValidator.IsValid(request.CallbackData))
            {
                return Results.Problem(
                    title: "A valid payment attempt and bounded callback payload are required.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var services = httpContext.RequestServices;
            if (services.GetService<IPaymentAttemptRepository>() is null ||
                services.GetService<IPaymentGatewayResolver>() is null ||
                services.GetService<ConfirmCoursePaymentService>() is null)
            {
                return Results.Problem(
                    title: "Payment confirmation is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            try
            {
                await services.GetRequiredService<ConfirmCoursePaymentService>()
                    .ConfirmAsync(attemptId, request.CallbackData!, cancellationToken);
                return Results.Ok(new { confirmed = true, attemptId });
            }
            catch (KeyNotFoundException)
            {
                return Results.Problem(
                    title: "Payment attempt was not found.",
                    statusCode: StatusCodes.Status404NotFound);
            }
            catch (ArgumentException exception)
            {
                return Results.Problem(
                    title: "Invalid payment callback.",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status400BadRequest);
            }
            catch (InvalidOperationException exception)
            {
                return Results.Problem(
                    title: "Payment could not be confirmed.",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status409Conflict);
            }
            catch (TimeoutException)
            {
                return Results.Problem(
                    title: "Payment verification is temporarily unavailable.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (Exception exception)
            {
                loggerFactory.CreateLogger("EduPlatform.Api.Payments.PaymentEndpoints")
                    .LogError(exception, "Payment confirmation failed for attempt {AttemptId}.", attemptId);
                return Results.Problem(
                    title: "Payment confirmation could not be completed.",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        }).AllowAnonymous()
            .AddEndpointFilter(new DistributedIdentityRateLimitFilter(
                IdentityRateLimitDescriptors.PaymentAttempt("payment.confirm")));

        return endpoints;
    }

    public sealed record StartCoursePaymentRequest(
        Guid PurchaseId,
        string ProviderCode,
        string IdempotencyKey);

    public sealed record PaymentCallbackRequest(Dictionary<string, string>? CallbackData);
}
