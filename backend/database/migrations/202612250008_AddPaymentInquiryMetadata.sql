-- Durable scheduling and audit metadata for payment inquiry/reconciliation.
-- Keep this migration safe when reconciliation fields were introduced by another deployment path.
IF OBJECT_ID(N'[commerce].[PaymentAttempts]',N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'commerce.PaymentAttempts',N'SucceededAt') IS NULL
        ALTER TABLE [commerce].[PaymentAttempts] ADD [SucceededAt] DATETIMEOFFSET NULL;
    IF COL_LENGTH(N'commerce.PaymentAttempts',N'NextInquiryAt') IS NULL
        ALTER TABLE [commerce].[PaymentAttempts] ADD [NextInquiryAt] DATETIMEOFFSET NULL;
    IF COL_LENGTH(N'commerce.PaymentAttempts',N'LastInquiryAt') IS NULL
        ALTER TABLE [commerce].[PaymentAttempts] ADD [LastInquiryAt] DATETIMEOFFSET NULL;
    IF COL_LENGTH(N'commerce.PaymentAttempts',N'InquiryCount') IS NULL
        ALTER TABLE [commerce].[PaymentAttempts] ADD [InquiryCount] INT NOT NULL
            CONSTRAINT [DF_PaymentAttempts_InquiryCount] DEFAULT(0);
    IF COL_LENGTH(N'commerce.PaymentAttempts',N'LastInquiryOutcome') IS NULL
        ALTER TABLE [commerce].[PaymentAttempts] ADD [LastInquiryOutcome] NVARCHAR(30) NULL;
    IF COL_LENGTH(N'commerce.PaymentAttempts',N'LastInquiryErrorCode') IS NULL
        ALTER TABLE [commerce].[PaymentAttempts] ADD [LastInquiryErrorCode] NVARCHAR(100) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name=N'IX_PaymentAttempts_Status_NextInquiryAt'
                   AND object_id=OBJECT_ID(N'[commerce].[PaymentAttempts]'))
        CREATE INDEX [IX_PaymentAttempts_Status_NextInquiryAt]
            ON [commerce].[PaymentAttempts]([Status],[NextInquiryAt]);
END;
GO
