-- Supports the serializable active-device range query used during license issuance.
-- Account and revocation columns lead the index so SQL Server can seek the
-- relevant range while evaluating the expiry predicate.
CREATE INDEX [IX_OfflineMediaLicenses_Student_Revoked_Expires]
    ON [commerce].[OfflineMediaLicenses] ([StudentAccountId], [RevokedAt], [ExpiresAt]);
GO
