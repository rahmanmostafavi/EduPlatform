-- Persistent session table for rotating refresh-token sessions.
-- Apply after 001_student_accounts.sql using the database deployment process.
IF OBJECT_ID(N'[identity].[StudentSessions]', N'U') IS NULL
BEGIN
    CREATE TABLE [identity].[StudentSessions]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [StudentAccountId] UNIQUEIDENTIFIER NOT NULL,
        [TokenFamilyId] UNIQUEIDENTIFIER NOT NULL,
        [RefreshTokenHash] CHAR(64) NOT NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL,
        [LastActivityAt] DATETIMEOFFSET NOT NULL,
        [RefreshTokenExpiresAt] DATETIMEOFFSET NOT NULL,
        [RevokedAt] DATETIMEOFFSET NULL,
        [DeviceLabel] NVARCHAR(120) NULL,
        [RowVersion] ROWVERSION NOT NULL,
        CONSTRAINT [PK_StudentSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudentSessions_StudentAccounts]
            FOREIGN KEY ([StudentAccountId]) REFERENCES [identity].[StudentAccounts] ([Id])
    );

    CREATE UNIQUE INDEX [IX_StudentSessions_RefreshTokenHash]
        ON [identity].[StudentSessions] ([RefreshTokenHash]);
    CREATE INDEX [IX_StudentSessions_StudentAccountId_RevokedAt_LastActivityAt]
        ON [identity].[StudentSessions] ([StudentAccountId], [RevokedAt], [LastActivityAt]);
END;
GO
