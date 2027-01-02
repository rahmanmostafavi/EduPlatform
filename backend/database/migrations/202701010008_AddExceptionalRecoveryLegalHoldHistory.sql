SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE [identity].[ExceptionalRecoveryLegalHoldEvents](
 [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_ExceptionalRecoveryLegalHoldEvents] PRIMARY KEY,
 [CaseId] uniqueidentifier NOT NULL,
 [ActorAdminAccountId] uniqueidentifier NOT NULL,
 [Action] int NOT NULL,
 [Reference] nvarchar(160) NULL,
 [OccurredAt] datetimeoffset(7) NOT NULL,
 CONSTRAINT [FK_RecoveryLegalHoldEvents_Case] FOREIGN KEY([CaseId]) REFERENCES [identity].[ExceptionalRecoveryCases]([Id]),
 CONSTRAINT [FK_RecoveryLegalHoldEvents_Admin] FOREIGN KEY([ActorAdminAccountId]) REFERENCES [identity].[AdminAccounts]([Id]),
 CONSTRAINT [CK_RecoveryLegalHoldEvents_Action] CHECK([Action] IN (1,2)),
 CONSTRAINT [CK_RecoveryLegalHoldEvents_Reference] CHECK(([Action]=1 AND [Reference] IS NOT NULL AND LEN([Reference]) BETWEEN 1 AND 160) OR ([Action]=2 AND [Reference] IS NULL))
);
CREATE INDEX [IX_RecoveryLegalHoldEvents_Case_Occurred] ON [identity].[ExceptionalRecoveryLegalHoldEvents]([CaseId],[OccurredAt]);
EXEC(N'CREATE OR ALTER TRIGGER [identity].[TR_RecoveryLegalHoldEvents_AppendOnly] ON [identity].[ExceptionalRecoveryLegalHoldEvents] AFTER UPDATE,DELETE AS
BEGIN SET NOCOUNT ON; THROW 51021,''Recovery legal-hold history is append-only.'',1; END;');
COMMIT TRANSACTION;
