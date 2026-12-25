-- Independent rotating refresh-token sessions for teacher accounts.
-- Apply after 011_teacher_accounts.sql.
IF OBJECT_ID(N'[identity].[TeacherSessions]', N'U') IS NULL
BEGIN
    CREATE TABLE [identity].[TeacherSessions]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [TeacherAccountId] UNIQUEIDENTIFIER NOT NULL,
        [TokenFamilyId] UNIQUEIDENTIFIER NOT NULL,
        [RefreshTokenHash] CHAR(64) NOT NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL,
        [LastActivityAt] DATETIMEOFFSET NOT NULL,
        [RefreshTokenExpiresAt] DATETIMEOFFSET NOT NULL,
        [RevokedAt] DATETIMEOFFSET NULL,
        [DeviceLabel] NVARCHAR(120) NULL,
        [RowVersion] ROWVERSION NOT NULL,
        CONSTRAINT [PK_TeacherSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TeacherSessions_TeacherAccounts]
            FOREIGN KEY ([TeacherAccountId]) REFERENCES [identity].[TeacherAccounts] ([Id])
    );

    CREATE UNIQUE INDEX [IX_TeacherSessions_RefreshTokenHash]
        ON [identity].[TeacherSessions] ([RefreshTokenHash]);
    CREATE INDEX [IX_TeacherSessions_TeacherAccountId_RevokedAt_LastActivityAt]
        ON [identity].[TeacherSessions] ([TeacherAccountId], [RevokedAt], [LastActivityAt]);
END;
GO
