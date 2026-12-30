-- Add proof-of-possession binding for Android Keystore public keys.
ALTER TABLE [commerce].[OfflineMediaLicenses]
    ADD [DevicePublicKey] VARCHAR(1024) NOT NULL
        CONSTRAINT [DF_OfflineMediaLicenses_DevicePublicKey] DEFAULT (''),
        [ProofNonceHash] VARCHAR(64) NOT NULL
        CONSTRAINT [DF_OfflineMediaLicenses_ProofNonceHash] DEFAULT (REPLICATE('0', 64));

ALTER TABLE [commerce].[OfflineMediaLicenses]
    ALTER COLUMN [DeviceId] VARCHAR(64) NOT NULL;

CREATE UNIQUE INDEX [IX_OfflineMediaLicenses_ProofNonceHash]
    ON [commerce].[OfflineMediaLicenses] ([ProofNonceHash]);
GO
