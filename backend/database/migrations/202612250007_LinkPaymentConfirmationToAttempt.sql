-- Record successful attempt completion and keep confirmation bound to the persisted attempt.
IF COL_LENGTH(N'commerce.PaymentAttempts', N'SucceededAt') IS NULL
    ALTER TABLE [commerce].[PaymentAttempts] ADD [SucceededAt] DATETIMEOFFSET NULL;
GO
