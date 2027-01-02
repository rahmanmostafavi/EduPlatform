-- Backfill inquiry scheduling for payment attempts whose provider initiation response was ambiguous.
-- Initiating attempts must be queried using the original idempotency key even when no provider reference was persisted.
IF OBJECT_ID(N'[commerce].[PaymentAttempts]', N'U') IS NOT NULL
BEGIN
    UPDATE [commerce].[PaymentAttempts]
       SET [NextInquiryAt] = DATEADD(MINUTE, 1, [CreatedAt])
     WHERE [Status] = 1 -- Initiating
       AND [NextInquiryAt] IS NULL;
END;
GO
