-- Append-only double-entry subledger for allocating verified course-payment net proceeds.
-- Gross charge and gateway fee are stored as reconciliation metadata; the journal allocates net proceeds.
IF OBJECT_ID(N'commerce.CourseRevenueLedgerTransactions', N'U') IS NULL
BEGIN
    CREATE TABLE [commerce].[CourseRevenueLedgerTransactions]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [PK_CourseRevenueLedgerTransactions] PRIMARY KEY,
        [CoursePurchaseId] UNIQUEIDENTIFIER NOT NULL,
        [SourceReference] NVARCHAR(100) NOT NULL,
        [CurrencyCode] CHAR(3) NOT NULL,
        [GrossAmount] BIGINT NOT NULL,
        [GatewayFeeAmount] BIGINT NOT NULL,
        [NetAmount] BIGINT NOT NULL,
        [PostedAt] DATETIMEOFFSET NOT NULL,
        CONSTRAINT [FK_CourseRevenueLedgerTransactions_CoursePurchases_CoursePurchaseId]
            FOREIGN KEY ([CoursePurchaseId]) REFERENCES [commerce].[CoursePurchases]([Id]),
        CONSTRAINT [CK_CourseRevenueLedgerTransactions_Amounts]
            CHECK ([GrossAmount] >= 0 AND [GatewayFeeAmount] >= 0 AND
                   [GatewayFeeAmount] <= [GrossAmount] AND
                   [NetAmount] = [GrossAmount] - [GatewayFeeAmount])
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CourseRevenueLedgerTransactions_CoursePurchaseId'
               AND object_id = OBJECT_ID(N'commerce.CourseRevenueLedgerTransactions'))
    CREATE UNIQUE INDEX [IX_CourseRevenueLedgerTransactions_CoursePurchaseId]
        ON [commerce].[CourseRevenueLedgerTransactions]([CoursePurchaseId]);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CourseRevenueLedgerTransactions_SourceReference'
               AND object_id = OBJECT_ID(N'commerce.CourseRevenueLedgerTransactions'))
    CREATE UNIQUE INDEX [IX_CourseRevenueLedgerTransactions_SourceReference]
        ON [commerce].[CourseRevenueLedgerTransactions]([SourceReference]);
GO

IF OBJECT_ID(N'commerce.CourseRevenueLedgerLines', N'U') IS NULL
BEGIN
    CREATE TABLE [commerce].[CourseRevenueLedgerLines]
    (
        [TransactionId] UNIQUEIDENTIFIER NOT NULL,
        [LineNumber] INT NOT NULL,
        [AccountCode] NVARCHAR(40) NOT NULL,
        [Direction] INT NOT NULL,
        [Amount] BIGINT NOT NULL,
        CONSTRAINT [PK_CourseRevenueLedgerLines] PRIMARY KEY ([TransactionId], [LineNumber]),
        CONSTRAINT [FK_CourseRevenueLedgerLines_CourseRevenueLedgerTransactions_TransactionId]
            FOREIGN KEY ([TransactionId]) REFERENCES [commerce].[CourseRevenueLedgerTransactions]([Id]),
        CONSTRAINT [CK_CourseRevenueLedgerLines_LineNumber] CHECK ([LineNumber] > 0),
        CONSTRAINT [CK_CourseRevenueLedgerLines_Amount] CHECK ([Amount] >= 0),
        CONSTRAINT [CK_CourseRevenueLedgerLines_Direction] CHECK ([Direction] IN (1, 2))
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CourseRevenueLedgerLines_TransactionId_AccountCode'
               AND object_id = OBJECT_ID(N'commerce.CourseRevenueLedgerLines'))
    CREATE UNIQUE INDEX [IX_CourseRevenueLedgerLines_TransactionId_AccountCode]
        ON [commerce].[CourseRevenueLedgerLines]([TransactionId], [AccountCode]);
GO

CREATE OR ALTER TRIGGER [commerce].[TR_CourseRevenueLedgerTransactions_AppendOnly]
ON [commerce].[CourseRevenueLedgerTransactions]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    THROW 51000, 'Course revenue ledger transactions are append-only.', 1;
END;
GO

CREATE OR ALTER TRIGGER [commerce].[TR_CourseRevenueLedgerLines_AppendOnly]
ON [commerce].[CourseRevenueLedgerLines]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    THROW 51001, 'Course revenue ledger lines are append-only.', 1;
END;
GO
