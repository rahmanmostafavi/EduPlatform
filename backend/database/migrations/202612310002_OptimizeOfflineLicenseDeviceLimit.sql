-- Supports the serializable active-device range query used during license issuance.
-- Account and revocation columns lead the index so SQL Server can seek the
-- relevant range while evaluating the expiry predicate.
IF OBJECT_ID(N'[commerce].[OfflineMediaLicenses]', N'U') IS NOT NULL
   AND NOT EXISTS
   (
       SELECT 1
       FROM sys.indexes
       WHERE [name] = N'IX_OfflineMediaLicenses_Student_Revoked_Expires'
         AND [object_id] = OBJECT_ID(N'[commerce].[OfflineMediaLicenses]')
   )
BEGIN
    CREATE INDEX [IX_OfflineMediaLicenses_Student_Revoked_Expires]
        ON [commerce].[OfflineMediaLicenses] ([StudentAccountId], [RevokedAt], [ExpiresAt]);
END;
GO
