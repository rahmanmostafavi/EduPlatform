namespace EduPlatform.Api.Identity;

/// <summary>Produces a safe conflict response for a teacher refresh deadlock victim.</summary>
public static class SqlServerDeadlockResponse
{
    public static IResult ForTeacher() => Results.Conflict(new
    {
        error = "The teacher session was refreshed concurrently. Use the credentials returned by the successful request, or sign in again."
    });
}
