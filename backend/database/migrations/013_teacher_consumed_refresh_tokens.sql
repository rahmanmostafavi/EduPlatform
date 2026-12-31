-- Replay-detection history for consumed teacher refresh tokens.
-- Apply after 012_teacher_sessions.sql.
IF OBJECT_ID(N'[identity].[ConsumedTeacherRefreshTokens]', N'U') IS NULL
BEGIN
    CREATE TABLE [identity].[ConsumedTeacherRefreshTokens]
    (
        [TokenHash] CHAR(64) NOT NULL,
        [SessionId] UNIQUEIDENTIFIER NOT NULL,
        [TokenFamilyId] UNIQUEIDENTIFIER NOT NULL,
        [TeacherAccountId] UNIQUEIDENTIFIER NOT NULL,
        [ConsumedAt] DATETIMEOFFSET NOT NULL,
        [ExpiresAt] DATETIMEOFFSET NOT NULL,
        CONSTRAINT [PK_ConsumedTeacherRefreshTokens] PRIMARY KEY ([TokenHash])
    );

    CREATE INDEX [IX_ConsumedTeacherRefreshTokens_TokenFamilyId]
        ON [identity].[ConsumedTeacherRefreshTokens] ([TokenFamilyId]);
    CREATE INDEX [IX_ConsumedTeacherRefreshTokens_ExpiresAt]
        ON [identity].[ConsumedTeacherRefreshTokens] ([ExpiresAt]);
END;
GO
