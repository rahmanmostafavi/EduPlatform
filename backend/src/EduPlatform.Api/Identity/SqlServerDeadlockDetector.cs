using Microsoft.Data.SqlClient;

namespace EduPlatform.Api.Identity;

/// <summary>Recognizes SQL Server deadlock-victim errors without leaking provider details to clients.</summary>
public static class SqlServerDeadlockDetector
{
    public const int DeadlockErrorNumber = 1205;

    public static bool IsDeadlock(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlException && IsDeadlockNumber(sqlException.Number))
                return true;
        }

        return false;
    }

    public static bool IsDeadlockNumber(int errorNumber) => errorNumber == DeadlockErrorNumber;
}
