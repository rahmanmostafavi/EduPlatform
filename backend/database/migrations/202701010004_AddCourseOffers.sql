IF SCHEMA_ID(N'commerce') IS NULL EXEC(N'CREATE SCHEMA [commerce]');
GO

IF OBJECT_ID(N'[commerce].[CourseOffers]', N'U') IS NULL
BEGIN
    CREATE TABLE [commerce].[CourseOffers]
    (
        [CourseId] uniqueidentifier NOT NULL,
        [CourseVersionId] uniqueidentifier NOT NULL,
        [CurrencyCode] char(3) NOT NULL CONSTRAINT [DF_CourseOffers_CurrencyCode] DEFAULT ('IRR'),
        [ListPriceAmount] bigint NOT NULL,
        [DiscountAmount] bigint NOT NULL,
        [TeacherRevenueShareBasisPoints] int NOT NULL,
        [IsAvailable] bit NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_CourseOffers] PRIMARY KEY ([CourseId]),
        CONSTRAINT [CK_CourseOffers_ListPrice] CHECK ([ListPriceAmount] > 0),
        CONSTRAINT [CK_CourseOffers_Discount] CHECK ([DiscountAmount] >= 0 AND [DiscountAmount] <= [ListPriceAmount]),
        CONSTRAINT [CK_CourseOffers_TeacherShare] CHECK ([TeacherRevenueShareBasisPoints] BETWEEN 0 AND 10000),
        CONSTRAINT [CK_CourseOffers_Currency] CHECK ([CurrencyCode] = 'IRR'),
        CONSTRAINT [FK_CourseOffers_Courses_CourseId] FOREIGN KEY ([CourseId])
            REFERENCES [content].[Courses] ([Id]),
        CONSTRAINT [FK_CourseOffers_CourseVersions_CourseVersionId] FOREIGN KEY ([CourseVersionId])
            REFERENCES [content].[CourseVersions] ([Id])
    );
    CREATE UNIQUE INDEX [IX_CourseOffers_CourseVersionId]
        ON [commerce].[CourseOffers] ([CourseVersionId]);
END;
GO
