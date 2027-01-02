-- Existing grants used client-supplied device identifiers and are not proof-bound.
-- Keep them readable for audit but mark them revoked before enabling key-bound grants.
IF OBJECT_ID(N'[commerce].[OfflineMediaLicenses]', N'U') IS NULL
    THROW 51000, 'OfflineMediaLicenses must exist before device-key binding.', 1;
GO

UPDATE [commerce].[OfflineMediaLicenses]
SET [RevokedAt] = COALESCE([RevokedAt], TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'))
WHERE [RevokedAt] IS NULL;
GO

IF COL_LENGTH(N'commerce.OfflineMediaLicenses', N'DevicePublicKey') IS NULL
    ALTER TABLE [commerce].[OfflineMediaLicenses]
        ADD [DevicePublicKey] VARCHAR(1024) NULL;
GO

IF COL_LENGTH(N'commerce.OfflineMediaLicenses', N'ProofNonceHash') IS NULL
    ALTER TABLE [commerce].[OfflineMediaLicenses]
        ADD [ProofNonceHash] VARCHAR(64) NULL;
GO

IF COL_LENGTH(N'commerce.OfflineMediaLicenses', N'ProofNonceHash') IS NOT NULL
   AND NOT EXISTS
   (
       SELECT 1
       FROM sys.indexes
       WHERE [name] = N'IX_OfflineMediaLicenses_ProofNonceHash'
         AND [object_id] = OBJECT_ID(N'[commerce].[OfflineMediaLicenses]')
   )
BEGIN
    CREATE UNIQUE INDEX [IX_OfflineMediaLicenses_ProofNonceHash]
        ON [commerce].[OfflineMediaLicenses] ([ProofNonceHash])
        WHERE [ProofNonceHash] IS NOT NULL;
END;
GO
