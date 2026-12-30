-- Student-owned course purchase snapshots and verified payment references.
IF SCHEMA_ID(N'commerce') IS NULL
    EXEC(N'CREATE SCHEMA [commerce]');
GO

IF OBJECT_ID(N'[commerce].[CoursePurchases]', N'U') IS NULL
BEGIN
    CREATE TABLE [commerce].[CoursePurchases]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [StudentAccountId] UNIQUEIDENTIFIER NOT NULL,
        [CourseId] UNIQUEIDENTIFIER NOT NULL,
        [CourseVersionId] UNIQUEIDENTIFIER NOT NULL,
        [TeacherId] UNIQUEIDENTIFIER NOT NULL,
        [CourseTitle] NVARCHAR(160) NOT NULL,
        [CourseVersionNumber] INT NOT NULL,
        [CurrencyCode] CHAR(3) NOT NULL,
        [ListPriceAmount] BIGINT NOT NULL,
        [DiscountAmount] BIGINT NOT NULL,
        [AmountDue] BIGINT NOT NULL,
        [Status] INT NOT NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL,
        [CompletedAt] DATETIMEOFFSET NULL,
        [PaymentProviderCode] NVARCHAR(40) NULL,
        [ProviderTransactionReference] NVARCHAR(200) NULL,
        [GatewayFeeAmount] BIGINT NULL,
        CONSTRAINT [PK_CoursePurchases] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CoursePurchases_StudentAccounts]
            FOREIGN KEY ([StudentAccountId]) REFERENCES [identity].[StudentAccounts] ([Id]),
        CONSTRAINT [FK_CoursePurchases_Courses]
            FOREIGN KEY ([CourseId]) REFERENCES [content].[Courses] ([Id]),
        CONSTRAINT [FK_CoursePurchases_CourseVersions]
            FOREIGN KEY ([CourseVersionId]) REFERENCES [content].[CourseVersions] ([Id]),
        CONSTRAINT [CK_CoursePurchases_Amounts]
            CHECK ([ListPriceAmount] > 0 AND [DiscountAmount] >= 0
                AND [DiscountAmount] <= [ListPriceAmount]
                AND [AmountDue] = [ListPriceAmount] - [DiscountAmount]),
        CONSTRAINT [CK_CoursePurchases_GatewayFee]
            CHECK ([GatewayFeeAmount] IS NULL OR
                ([GatewayFeeAmount] >= 0 AND [GatewayFeeAmount] <= [AmountDue]))
    );

    CREATE INDEX [IX_CoursePurchases_StudentAccountId_CreatedAt]
        ON [commerce].[CoursePurchases] ([StudentAccountId], [CreatedAt]);

    CREATE INDEX [IX_CoursePurchases_CourseId_CourseVersionId]
        ON [commerce].[CoursePurchases] ([CourseId], [CourseVersionId]);

    CREATE UNIQUE INDEX [IX_CoursePurchases_ProviderTransaction]
        ON [commerce].[CoursePurchases] ([PaymentProviderCode], [ProviderTransactionReference])
        WHERE [PaymentProviderCode] IS NOT NULL
          AND [ProviderTransactionReference] IS NOT NULL;
END;
GO
