SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE [identity].[ExceptionalRecoveryEvidenceAccess] DROP CONSTRAINT [FK_RecoveryAccess_Admin];
ALTER TABLE [identity].[ExceptionalRecoveryEvidenceAccess] ALTER COLUMN [ActorAdminAccountId] uniqueidentifier NULL;
ALTER TABLE [identity].[ExceptionalRecoveryEvidenceAccess] ADD [IsSystemActor] bit NOT NULL CONSTRAINT [DF_RecoveryAccess_SystemActor] DEFAULT(0);
GO
ALTER TABLE [identity].[ExceptionalRecoveryEvidenceAccess] ADD CONSTRAINT [FK_RecoveryAccess_Admin] FOREIGN KEY([ActorAdminAccountId]) REFERENCES [identity].[AdminAccounts]([Id]);
ALTER TABLE [identity].[ExceptionalRecoveryEvidenceAccess] ADD CONSTRAINT [CK_RecoveryEvidenceAccess_Actor] CHECK (([IsSystemActor]=1 AND [ActorAdminAccountId] IS NULL) OR ([IsSystemActor]=0 AND [ActorAdminAccountId] IS NOT NULL));
GO
EXEC(N'CREATE OR ALTER TRIGGER [identity].[TR_RecoveryEvidence_ImmutableAfterErasure] ON [identity].[ExceptionalRecoveryEvidence] AFTER UPDATE,DELETE AS
BEGIN SET NOCOUNT ON;
 IF EXISTS (SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.[Id]=d.[Id] WHERE i.[Id] IS NULL) THROW 51031,''Recovery evidence rows cannot be deleted.'',1;
 IF EXISTS (SELECT 1 FROM deleted d JOIN inserted i ON i.[Id]=d.[Id] WHERE d.[DeletedAt] IS NOT NULL OR i.[DeletedAt] IS NULL OR i.[DeletedAt]<d.[CapturedAt] OR i.[Category]<>d.[Category] OR i.[CaseId]<>d.[CaseId] OR i.[SourceType]<>d.[SourceType] OR i.[SourceRecordId]<>d.[SourceRecordId] OR i.[CapturedAt]<>d.[CapturedAt] OR DATALENGTH(i.[Sha256Digest])<>0 OR DATALENGTH(i.[EncryptedSnapshot])<>0 OR DATALENGTH(i.[Nonce])<>0 OR DATALENGTH(i.[AuthenticationTag])<>0 OR i.[EncryptionKeyId]<>N'''') THROW 51032,''Recovery evidence permits only one-way cryptographic erasure.'',1;
END;');
GO
COMMIT TRANSACTION;