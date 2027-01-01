SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF SCHEMA_ID(N'identity') IS NULL
    EXEC(N'CREATE SCHEMA [identity]');

IF OBJECT_ID(N'[identity].[StudentPhoneChangeRequests]', N'U') IS NULL
BEGIN
    CREATE TABLE [identity].[StudentPhoneChangeRequests]
    (
        [Id] uniqueidentifier NOT NULL,
        [StudentAccountId] uniqueidentifier NOT NULL,
        [CurrentPhoneNumberE164] nvarchar(13) NOT NULL,
        [NewPhoneNumberE164] nvarchar(13) NOT NULL,
        [InitiatingSessionId] uniqueidentifier NOT NULL,
        [DeviceLabel] nvarchar(120) NULL,
        [RequestedAt] datetimeoffset(7) NOT NULL,
        [ExpiresAt] datetimeoffset(7) NOT NULL,
        [Status] int NOT NULL,
        [ResolvedAt] datetimeoffset(7) NULL,
        CONSTRAINT [PK_StudentPhoneChangeRequests] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudentPhoneChangeRequests_StudentAccounts]
            FOREIGN KEY ([StudentAccountId])
            REFERENCES [identity].[StudentAccounts] ([Id])
            ON DELETE NO ACTION,
        CONSTRAINT [CK_StudentPhoneChangeRequests_Status]
            CHECK ([Status] IN (1, 2, 3, 4, 5)),
        CONSTRAINT [CK_StudentPhoneChangeRequests_Expiry]
            CHECK ([ExpiresAt] > [RequestedAt]),
        CONSTRAINT [CK_StudentPhoneChangeRequests_PhoneNumbers]
            CHECK ([CurrentPhoneNumberE164] <> [NewPhoneNumberE164])
    );

    CREATE UNIQUE INDEX [UX_StudentPhoneChangeRequests_OnePendingPerAccount]
        ON [identity].[StudentPhoneChangeRequests] ([StudentAccountId])
        WHERE [Status] = 1;

    CREATE UNIQUE INDEX [UX_StudentPhoneChangeRequests_OnePendingPerNewPhone]
        ON [identity].[StudentPhoneChangeRequests] ([NewPhoneNumberE164])
        WHERE [Status] = 1;

    CREATE INDEX [IX_StudentPhoneChangeRequests_StudentAccountId_RequestedAt]
        ON [identity].[StudentPhoneChangeRequests] ([StudentAccountId], [RequestedAt]);

    CREATE INDEX [IX_StudentPhoneChangeRequests_Status_ExpiresAt]
        ON [identity].[StudentPhoneChangeRequests] ([Status], [ExpiresAt]);
END;

COMMIT TRANSACTION;
