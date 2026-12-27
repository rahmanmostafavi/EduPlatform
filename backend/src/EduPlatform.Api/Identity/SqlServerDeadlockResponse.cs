using Microsoft.AspNetCore.Http;

namespace EduPlatform.Api.Identity;

/// <summary>Produces safe refresh-conflict responses for deadlock victims.</summary>
public static class SqlServerDeadlockResponse
{
    public static IResult ForStudent() => Results.Conflict(new
    {
        error = "The session was refreshed concurrently. Use the credentials returned by the successful request, or sign in again."
    });

    public static IResult ForTeacher() => Results.Conflict(new
    {
        error = "The teacher session was refreshed concurrently. Use the credentials returned by the successful request, or sign in again."
    });
}
