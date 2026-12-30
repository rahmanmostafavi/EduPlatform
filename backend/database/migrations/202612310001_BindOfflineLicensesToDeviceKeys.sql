-- Existing grants used client-supplied device identifiers and are not proof-bound.
-- Keep them readable for audit but mark them revoked before enabling key-bound grants.
UPDATE [commerce].[OfflineMediaLicenses]
SET [RevokedAt] = COALESCE([RevokedAt], SYSUTCDATETIME())
WHERE [RevokedAt] IS NULL;

ALTER TABLE [commerce].[OfflineMediaLicenses]
    ADD [DevicePublicKey] VARCHAR(1024) NULL,
        [ProofNonceHash] VARCHAR(64) NULL;

CREATE UNIQUE INDEX [IX_OfflineMediaLicenses_ProofNonceHash]
    ON [commerce].[OfflineMediaLicenses] ([ProofNonceHash])
    WHERE [ProofNonceHash] IS NOT NULL;
GO
