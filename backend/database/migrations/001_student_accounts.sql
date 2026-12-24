-- EduPlatform initial Identity schema migration.
-- Apply using the database deployment process; the API does not auto-apply migrations.
IF SCHEMA_ID(N'identity') IS NULL
    EXEC(N'CREATE SCHEMA [identity]');
GO

IF OBJECT_ID(N'[identity].[StudentAccounts]', N'U') IS NULL
BEGIN
    CREATE TABLE [identity].[StudentAccounts]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [PhoneNumberE164] NVARCHAR(13) NOT NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL,
        [Status] INT NOT NULL,
        CONSTRAINT [PK_StudentAccounts] PRIMARY KEY ([Id])
    );

    CREATE UNIQUE INDEX [IX_StudentAccounts_PhoneNumberE164]
        ON [identity].[StudentAccounts] ([PhoneNumberE164]);
END;
GO
