using System.Text.RegularExpressions;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class OfflineMediaLicenseSqlServerTests
{
    [Fact]
    public async Task StandaloneOfflineLicenseScriptsApplyAfterEfCoreSchemaAndCreateExpectedIndexes()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformOfflineLicenseMigration_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            await using (var context = new EduPlatformDbContext(options))
            {
                await context.Database.MigrateAsync();
            }

            var repositoryRoot = FindRepositoryRoot();
            var migrationDirectory = Path.Combine(repositoryRoot, "backend", "database", "migrations");
            var scripts = new[]
            {
                "202612300001_InitialOfflineMediaLicenses.sql",
                "202612310001_BindOfflineLicensesToDeviceKeys.sql",
                "202612310002_OptimizeOfflineLicenseDeviceLimit.sql"
            };

            await using (var connection = new SqlConnection(databaseBuilder.ConnectionString))
            {
                await connection.OpenAsync();
                // Re-applying the complete script set must be safe for deployment retries.
                for (var pass = 0; pass < 2; pass++)
                {
                    foreach (var scriptName in scripts)
                    {
                        var script = await File.ReadAllTextAsync(Path.Combine(migrationDirectory, scriptName));
                        var batches = Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                        foreach (var batch in batches.Where(x => !string.IsNullOrWhiteSpace(x)))
                        {
                            await using var command = connection.CreateCommand();
                            command.CommandText = batch;
                            command.CommandTimeout = 60;
                            await command.ExecuteNonQueryAsync();
                        }
                    }
                }

                await using var verify = connection.CreateCommand();
                verify.CommandText = """
                    SELECT
                        CASE WHEN COL_LENGTH(N'commerce.OfflineMediaLicenses', N'DevicePublicKey') IS NOT NULL THEN 1 ELSE 0 END,
                        CASE WHEN COL_LENGTH(N'commerce.OfflineMediaLicenses', N'ProofNonceHash') IS NOT NULL THEN 1 ELSE 0 END,
                        (SELECT COUNT(*) FROM sys.indexes
                         WHERE [object_id] = OBJECT_ID(N'commerce.OfflineMediaLicenses')
                           AND [name] IN (
                             N'IX_OfflineMediaLicenses_LicenseTokenHash',
                             N'IX_OfflineMediaLicenses_Student_Device_Revoked',
                             N'IX_OfflineMediaLicenses_Entitlement_Device',
                             N'IX_OfflineMediaLicenses_ProofNonceHash',
                             N'IX_OfflineMediaLicenses_Student_Revoked_Expires'))
                    """;
                await using var reader = await verify.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal(1, reader.GetInt32(0));
                Assert.Equal(1, reader.GetInt32(1));
                Assert.Equal(5, reader.GetInt32(2));
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText =
                $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "backend", "database", "migrations")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException(
            "Could not locate backend/database/migrations from the test output directory.");
    }
}
