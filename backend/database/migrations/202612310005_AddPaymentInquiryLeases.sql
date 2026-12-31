-- Distributed worker leases for payment reconciliation.
IF COL_LENGTH(N'commerce.PaymentAttempts',N'InquiryLeaseId') IS NULL
    ALTER TABLE [commerce].[PaymentAttempts] ADD [InquiryLeaseId] UNIQUEIDENTIFIER NULL;
IF COL_LENGTH(N'commerce.PaymentAttempts',N'InquiryLeaseUntil') IS NULL
    ALTER TABLE [commerce].[PaymentAttempts] ADD [InquiryLeaseUntil] DATETIMEOFFSET NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name=N'IX_PaymentAttempts_InquiryLeaseUntil_NextInquiryAt'
               AND object_id=OBJECT_ID(N'[commerce].[PaymentAttempts]'))
    CREATE INDEX [IX_PaymentAttempts_InquiryLeaseUntil_NextInquiryAt]
        ON [commerce].[PaymentAttempts]([InquiryLeaseUntil],[NextInquiryAt])
        INCLUDE ([Status],[CreatedAt]);
GO
