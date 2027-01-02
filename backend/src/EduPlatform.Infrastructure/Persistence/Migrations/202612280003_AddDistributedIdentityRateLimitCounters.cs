using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612280003_AddDistributedIdentityRateLimitCounters")]
public sealed class AddDistributedIdentityRateLimitCounters : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE [identity].[IdentityRateLimitCounters]
            (
                [PolicyId] varchar(80) NOT NULL,
                [PartitionDigest] binary(32) NOT NULL,
                [WindowStartUtc] datetime2(0) NOT NULL,
                [Counter] int NOT NULL,
                [ExpiresAtUtc] datetime2(0) NOT NULL,
                CONSTRAINT [PK_IdentityRateLimitCounters]
                    PRIMARY KEY CLUSTERED ([PolicyId], [PartitionDigest], [WindowStartUtc]),
                CONSTRAINT [CK_IdentityRateLimitCounters_Counter]
                    CHECK ([Counter] >= 0)
            );

            CREATE INDEX [IX_IdentityRateLimitCounters_ExpiresAtUtc]
                ON [identity].[IdentityRateLimitCounters] ([ExpiresAtUtc]);
            """);

        migrationBuilder.Sql("""
            CREATE OR ALTER PROCEDURE [identity].[ConsumeRateLimitBuckets]
                @BucketsJson nvarchar(4000),
                @NowUtc datetime2(0),
                @Allowed bit OUTPUT
            AS
            BEGIN
                SET NOCOUNT ON;
                SET XACT_ABORT ON;

                -- Optimistically allow the batch; any exhausted bucket flips this to 0.
                SET @Allowed = 1;

                IF ISJSON(@BucketsJson) <> 1 OR LEFT(LTRIM(@BucketsJson), 1) <> '['
                    THROW 51020, 'Invalid rate-limit bucket payload.', 1;

                DECLARE @Buckets TABLE
                (
                    [PolicyId] varchar(80) NOT NULL,
                    [PartitionDigest] binary(32) NOT NULL,
                    [WindowSeconds] int NOT NULL,
                    [PermitLimit] int NOT NULL,
                    [WindowStartUtc] datetime2(0) NOT NULL,
                    [ExpiresAtUtc] datetime2(0) NOT NULL,
                    PRIMARY KEY ([PolicyId], [PartitionDigest], [WindowStartUtc])
                );

                INSERT INTO @Buckets
                    ([PolicyId], [PartitionDigest], [WindowSeconds], [PermitLimit],
                     [WindowStartUtc], [ExpiresAtUtc])
                SELECT
                    parsed.[PolicyId],
                    CONVERT(binary(32), parsed.[DigestHex], 2),
                    parsed.[WindowSeconds],
                    parsed.[PermitLimit],
                    DATEADD(SECOND,
                        -CONVERT(int, DATEDIFF_BIG(SECOND, CONVERT(datetime2(0), '19700101'), @NowUtc)
                            % parsed.[WindowSeconds]),
                        @NowUtc),
                    DATEADD(SECOND,
                        parsed.[WindowSeconds] * 2,
                        DATEADD(SECOND,
                            -CONVERT(int, DATEDIFF_BIG(SECOND, CONVERT(datetime2(0), '19700101'), @NowUtc)
                                % parsed.[WindowSeconds]),
                            @NowUtc))
                FROM OPENJSON(@BucketsJson)
                WITH
                (
                    [PolicyId] varchar(80) '$.policyId',
                    [DigestHex] varchar(64) '$.digestHex',
                    [WindowSeconds] int '$.windowSeconds',
                    [PermitLimit] int '$.permitLimit'
                ) AS parsed
                WHERE parsed.[PolicyId] IS NOT NULL
                  AND LEN(parsed.[PolicyId]) BETWEEN 1 AND 80
                  AND parsed.[DigestHex] IS NOT NULL
                  AND LEN(parsed.[DigestHex]) = 64
                  AND TRY_CONVERT(binary(32), parsed.[DigestHex], 2) IS NOT NULL
                  AND parsed.[WindowSeconds] BETWEEN 1 AND 86400
                  AND parsed.[PermitLimit] BETWEEN 1 AND 1000000;

                IF (SELECT COUNT(*) FROM @Buckets) NOT BETWEEN 1 AND 8
                    THROW 51021, 'Rate-limit bucket count or values are invalid.', 1;

                IF (SELECT COUNT(*) FROM OPENJSON(@BucketsJson)) <> (SELECT COUNT(*) FROM @Buckets)
                    THROW 51022, 'One or more rate-limit buckets are invalid.', 1;

                DECLARE
                    @PolicyId varchar(80),
                    @Digest binary(32),
                    @WindowStart datetime2(0),
                    @ExpiresAt datetime2(0),
                    @PermitLimit int,
                    @CurrentCount int;

                BEGIN TRY
                    BEGIN TRANSACTION;

                    DECLARE bucket_cursor CURSOR LOCAL FAST_FORWARD FOR
                        SELECT [PolicyId], [PartitionDigest], [WindowStartUtc],
                               [ExpiresAtUtc], [PermitLimit]
                        FROM @Buckets
                        ORDER BY [PolicyId], [PartitionDigest], [WindowStartUtc];

                    OPEN bucket_cursor;
                    FETCH NEXT FROM bucket_cursor
                        INTO @PolicyId, @Digest, @WindowStart, @ExpiresAt, @PermitLimit;

                    WHILE @@FETCH_STATUS = 0
                    BEGIN
                        SET @CurrentCount = NULL;

                        SELECT @CurrentCount = [Counter]
                        FROM [identity].[IdentityRateLimitCounters] WITH (UPDLOCK, HOLDLOCK)
                        WHERE [PolicyId] = @PolicyId
                          AND [PartitionDigest] = @Digest
                          AND [WindowStartUtc] = @WindowStart;

                        IF @CurrentCount IS NULL
                        BEGIN
                            INSERT INTO [identity].[IdentityRateLimitCounters]
                                ([PolicyId], [PartitionDigest], [WindowStartUtc], [Counter], [ExpiresAtUtc])
                            VALUES
                                (@PolicyId, @Digest, @WindowStart, 1, @ExpiresAt);
                        END
                        ELSE IF @CurrentCount >= @PermitLimit
                        BEGIN
                            SET @Allowed = 0;
                            BREAK;
                        END
                        ELSE
                        BEGIN
                            UPDATE [identity].[IdentityRateLimitCounters]
                            SET [Counter] = [Counter] + 1,
                                [ExpiresAtUtc] = CASE
                                    WHEN [ExpiresAtUtc] < @ExpiresAt THEN @ExpiresAt
                                    ELSE [ExpiresAtUtc]
                                END
                            WHERE [PolicyId] = @PolicyId
                              AND [PartitionDigest] = @Digest
                              AND [WindowStartUtc] = @WindowStart;
                        END;

                        FETCH NEXT FROM bucket_cursor
                            INTO @PolicyId, @Digest, @WindowStart, @ExpiresAt, @PermitLimit;
                    END;

                    CLOSE bucket_cursor;
                    DEALLOCATE bucket_cursor;

                    IF @Allowed = 0
                    BEGIN
                        ROLLBACK TRANSACTION;
                        RETURN;
                    END;

                    SET @Allowed = 1;
                    COMMIT TRANSACTION;
                END TRY
                BEGIN CATCH
                    IF CURSOR_STATUS('local', 'bucket_cursor') >= 0
                        CLOSE bucket_cursor;
                    IF CURSOR_STATUS('local', 'bucket_cursor') > -3
                        DEALLOCATE bucket_cursor;
                    IF XACT_STATE() <> 0
                        ROLLBACK TRANSACTION;
                    THROW;
                END CATCH;
            END;
            """);

        migrationBuilder.Sql("""
            CREATE OR ALTER PROCEDURE [identity].[PurgeExpiredIdentityRateLimitCounters]
                @NowUtc datetime2(0),
                @BatchSize int
            AS
            BEGIN
                SET NOCOUNT ON;

                IF @BatchSize NOT BETWEEN 1 AND 5000
                    THROW 51023, 'Rate-limit cleanup batch size is invalid.', 1;

                DELETE TOP (@BatchSize)
                FROM [identity].[IdentityRateLimitCounters] WITH (ROWLOCK)
                WHERE [ExpiresAtUtc] <= @NowUtc;

                SELECT @@ROWCOUNT;
            END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS [identity].[PurgeExpiredIdentityRateLimitCounters];");
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS [identity].[ConsumeRateLimitBuckets];");
        migrationBuilder.DropTable(name: "IdentityRateLimitCounters", schema: "identity");
    }
}
