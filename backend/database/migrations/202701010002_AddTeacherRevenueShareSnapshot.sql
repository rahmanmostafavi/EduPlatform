-- Preserve the teacher revenue-share rate agreed at the time of each purchase.
-- NULL means a legacy purchase whose historical rate is unknown and must not be guessed.
IF COL_LENGTH(N'commerce.CoursePurchases', N'TeacherRevenueShareBasisPoints') IS NULL
BEGIN
    ALTER TABLE [commerce].[CoursePurchases]
        ADD [TeacherRevenueShareBasisPoints] INT NULL;

    ALTER TABLE [commerce].[CoursePurchases]
        ADD CONSTRAINT [CK_CoursePurchases_TeacherRevenueShare]
        CHECK ([TeacherRevenueShareBasisPoints] IS NULL OR
            [TeacherRevenueShareBasisPoints] BETWEEN 0 AND 10000);
END;
GO
