-- Durable checkout idempotency keys. Expired records are tombstones and are not
-- deleted until a separately approved post-expiry retention policy is implemented.
IF OBJECT_ID(N'[commerce].[CheckoutIdempotencyRecords]', N'U') IS NULL
BEGIN
    CREATE TABLE [commerce].[CheckoutIdempotencyRecords]
    (
        [KeyHash] BINARY(32) NOT NULL,
        [StudentAccountId] UNIQUEIDENTIFIER NOT NULL,
        [CourseId] UNIQUEIDENTIFIER NOT NULL,
        [RequestFingerprint] BINARY(32) NOT NULL,
        [PurchaseId] UNIQUEIDENTIFIER NOT NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL,
        [ExpiresAt] DATETIMEOFFSET NOT NULL,
        CONSTRAINT [PK_CheckoutIdempotencyRecords] PRIMARY KEY ([KeyHash]),
        CONSTRAINT [FK_CheckoutIdempotencyRecords_StudentAccounts]
            FOREIGN KEY ([StudentAccountId]) REFERENCES [identity].[StudentAccounts] ([Id]),
        CONSTRAINT [FK_CheckoutIdempotencyRecords_Courses]
            FOREIGN KEY ([CourseId]) REFERENCES [content].[Courses] ([Id]),
        CONSTRAINT [FK_CheckoutIdempotencyRecords_CoursePurchases]
            FOREIGN KEY ([PurchaseId]) REFERENCES [commerce].[CoursePurchases] ([Id]),
        CONSTRAINT [CK_CheckoutIdempotencyRecords_HashLengths]
            CHECK (DATALENGTH([KeyHash]) = 32 AND DATALENGTH([RequestFingerprint]) = 32),
        CONSTRAINT [CK_CheckoutIdempotencyRecords_Expiry]
            CHECK ([ExpiresAt] > [CreatedAt])
    );

    CREATE UNIQUE INDEX [IX_CheckoutIdempotencyRecords_PurchaseId]
        ON [commerce].[CheckoutIdempotencyRecords] ([PurchaseId]);

    CREATE INDEX [IX_CheckoutIdempotencyRecords_Student_Course_Expiry]
        ON [commerce].[CheckoutIdempotencyRecords] ([StudentAccountId], [CourseId], [ExpiresAt]);
END;
GO
