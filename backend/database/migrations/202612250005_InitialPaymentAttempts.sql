-- Durable checkout sessions and idempotency keys.
IF OBJECT_ID(N'[commerce].[PaymentAttempts]',N'U') IS NULL
BEGIN
 CREATE TABLE [commerce].[PaymentAttempts](
  [Id] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [PK_PaymentAttempts] PRIMARY KEY,
  [CoursePurchaseId] UNIQUEIDENTIFIER NOT NULL,
  [ProviderCode] NVARCHAR(40) NOT NULL,
  [IdempotencyKey] NVARCHAR(100) NOT NULL,
  [ProviderPaymentReference] NVARCHAR(200) NULL,
  [RedirectUrl] NVARCHAR(2048) NULL,
  [Status] INT NOT NULL,
  [CreatedAt] DATETIMEOFFSET NOT NULL,
  [ExpiresAt] DATETIMEOFFSET NOT NULL,
  [InitiatedAt] DATETIMEOFFSET NULL,
  [FailedAt] DATETIMEOFFSET NULL,
  [SucceededAt] DATETIMEOFFSET NULL,
  [FailureCode] NVARCHAR(100) NULL,
  [NextInquiryAt] DATETIMEOFFSET NULL,
  [LastInquiryAt] DATETIMEOFFSET NULL,
  [InquiryCount] INT NOT NULL CONSTRAINT [DF_PaymentAttempts_InquiryCount] DEFAULT(0),
  [LastInquiryOutcome] NVARCHAR(30) NULL,
  [LastInquiryErrorCode] NVARCHAR(100) NULL,
  CONSTRAINT [FK_PaymentAttempts_CoursePurchases] FOREIGN KEY([CoursePurchaseId]) REFERENCES [commerce].[CoursePurchases]([Id]),
  CONSTRAINT [CK_PaymentAttempts_Expiry] CHECK([ExpiresAt]>[CreatedAt])
 );
 CREATE UNIQUE INDEX [IX_PaymentAttempts_ProviderCode_IdempotencyKey] ON [commerce].[PaymentAttempts]([ProviderCode],[IdempotencyKey]);
 CREATE UNIQUE INDEX [IX_PaymentAttempts_ProviderCode_ProviderPaymentReference] ON [commerce].[PaymentAttempts]([ProviderCode],[ProviderPaymentReference]) WHERE [ProviderPaymentReference] IS NOT NULL;
 CREATE INDEX [IX_PaymentAttempts_CoursePurchaseId_CreatedAt] ON [commerce].[PaymentAttempts]([CoursePurchaseId],[CreatedAt]);
 CREATE INDEX [IX_PaymentAttempts_Status_NextInquiryAt] ON [commerce].[PaymentAttempts]([Status],[NextInquiryAt]);
END;
GO
