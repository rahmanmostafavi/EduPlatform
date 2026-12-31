-- Device-bound offline playback licenses. Raw license secrets are never stored.
IF SCHEMA_ID(N'commerce') IS NULL EXEC(N'CREATE SCHEMA [commerce]');
GO
IF OBJECT_ID(N'[commerce].[OfflineMediaLicenses]', N'U') IS NULL
BEGIN
    CREATE TABLE [commerce].[OfflineMediaLicenses]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [CourseEntitlementId] UNIQUEIDENTIFIER NOT NULL,
        [StudentAccountId] UNIQUEIDENTIFIER NOT NULL,
        [DeviceId] NVARCHAR(128) NOT NULL,
        [LicenseTokenHash] VARCHAR(64) NOT NULL,
        [IssuedAt] DATETIMEOFFSET NOT NULL,
        [ExpiresAt] DATETIMEOFFSET NOT NULL,
        [RevokedAt] DATETIMEOFFSET NULL,
        CONSTRAINT [PK_OfflineMediaLicenses] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OfflineMediaLicenses_CourseEntitlements]
            FOREIGN KEY ([CourseEntitlementId]) REFERENCES [commerce].[CourseEntitlements] ([Id]),
        CONSTRAINT [FK_OfflineMediaLicenses_StudentAccounts]
            FOREIGN KEY ([StudentAccountId]) REFERENCES [identity].[StudentAccounts] ([Id]),
        CONSTRAINT [CK_OfflineMediaLicenses_Validity]
            CHECK ([ExpiresAt] > [IssuedAt] AND [ExpiresAt] <= DATEADD(DAY, 180, [IssuedAt])),
        CONSTRAINT [CK_OfflineMediaLicenses_TokenHash]
            CHECK (LEN([LicenseTokenHash]) = 64)
    );

    CREATE UNIQUE INDEX [IX_OfflineMediaLicenses_LicenseTokenHash]
        ON [commerce].[OfflineMediaLicenses] ([LicenseTokenHash]);
    CREATE INDEX [IX_OfflineMediaLicenses_Student_Device_Revoked]
        ON [commerce].[OfflineMediaLicenses] ([StudentAccountId], [DeviceId], [RevokedAt]);
    CREATE INDEX [IX_OfflineMediaLicenses_Entitlement_Device]
        ON [commerce].[OfflineMediaLicenses] ([CourseEntitlementId], [DeviceId]);
END;
GO
