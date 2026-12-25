-- Independent teacher authentication accounts.
-- Apply after the teacher profile schema migration. Existing teacher profiles intentionally
-- remain without accounts; no phone numbers or teacher identities are synthesized.
IF OBJECT_ID(N'[identity].[TeacherAccounts]', N'U') IS NULL
BEGIN
    CREATE TABLE [identity].[TeacherAccounts]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [PhoneNumberE164] NVARCHAR(13) NOT NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL,
        [Status] INT NOT NULL,
        CONSTRAINT [PK_TeacherAccounts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TeacherAccounts_TeacherProfiles]
            FOREIGN KEY ([Id]) REFERENCES [identity].[TeacherProfiles] ([Id])
    );

    CREATE UNIQUE INDEX [IX_TeacherAccounts_PhoneNumberE164]
        ON [identity].[TeacherAccounts] ([PhoneNumberE164]);
END;
GO
