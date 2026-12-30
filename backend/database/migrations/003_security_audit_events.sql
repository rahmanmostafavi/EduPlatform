-- Append-only security audit records. Apply after migration 002_student_sessions.sql.
IF OBJECT_ID(N'[identity].[SecurityAuditEvents]', N'U') IS NULL
BEGIN
    CREATE TABLE [identity].[SecurityAuditEvents]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [OccurredAt] DATETIMEOFFSET NOT NULL,
        [EventType] NVARCHAR(80) NOT NULL,
        [AccountId] UNIQUEIDENTIFIER NULL,
        [SessionId] UNIQUEIDENTIFIER NULL,
        [Outcome] NVARCHAR(40) NOT NULL,
        [Source] NVARCHAR(80) NULL,
        CONSTRAINT [PK_SecurityAuditEvents] PRIMARY KEY ([Id])
    );

    CREATE INDEX [IX_SecurityAuditEvents_AccountId_OccurredAt]
        ON [identity].[SecurityAuditEvents] ([AccountId], [OccurredAt]);
    CREATE INDEX [IX_SecurityAuditEvents_EventType_OccurredAt]
        ON [identity].[SecurityAuditEvents] ([EventType], [OccurredAt]);
END;
GO
