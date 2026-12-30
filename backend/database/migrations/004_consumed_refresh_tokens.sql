IF SCHEMA_ID(N'identity') IS NULL EXEC(N'CREATE SCHEMA [identity]');
GO

CREATE TABLE [identity].[ConsumedStudentRefreshTokens]
(
    [TokenHash] CHAR(64) NOT NULL,
    [SessionId] UNIQUEIDENTIFIER NOT NULL,
    [TokenFamilyId] UNIQUEIDENTIFIER NOT NULL,
    [StudentAccountId] UNIQUEIDENTIFIER NOT NULL,
    [ConsumedAt] DATETIMEOFFSET NOT NULL,
    [ExpiresAt] DATETIMEOFFSET NOT NULL,
    CONSTRAINT [PK_ConsumedStudentRefreshTokens] PRIMARY KEY ([TokenHash])
);
GO

CREATE INDEX [IX_ConsumedStudentRefreshTokens_TokenFamilyId]
    ON [identity].[ConsumedStudentRefreshTokens] ([TokenFamilyId]);
GO

CREATE INDEX [IX_ConsumedStudentRefreshTokens_ExpiresAt]
    ON [identity].[ConsumedStudentRefreshTokens] ([ExpiresAt]);
GO