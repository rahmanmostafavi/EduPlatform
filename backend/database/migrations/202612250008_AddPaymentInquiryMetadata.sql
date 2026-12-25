-- Durable scheduling and audit metadata for payment inquiry/reconciliation.
IF COL_LENGTH(N'commerce.PaymentAttempts',N'NextInquiryAt') IS NULL
BEGIN
 ALTER TABLE [commerce].[PaymentAttempts] ADD
  [NextInquiryAt] DATETIMEOFFSET NULL,
  [LastInquiryAt] DATETIMEOFFSET NULL,
  [InquiryCount] INT NOT NULL CONSTRAINT [DF_PaymentAttempts_InquiryCount] DEFAULT(0),
  [LastInquiryOutcome] NVARCHAR(30) NULL,
  [LastInquiryErrorCode] NVARCHAR(100) NULL;
 CREATE INDEX [IX_PaymentAttempts_Status_NextInquiryAt]
  ON [commerce].[PaymentAttempts]([Status],[NextInquiryAt]);
END;
GO
