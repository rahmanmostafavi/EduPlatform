-- Prevent concurrent requests from creating multiple incomplete purchases
-- for the same student and published course version.
IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE [name] = N'IX_CoursePurchases_StudentAccountId_CourseVersionId_Open'
      AND [object_id] = OBJECT_ID(N'[commerce].[CoursePurchases]')
)
BEGIN
    CREATE UNIQUE INDEX [IX_CoursePurchases_StudentAccountId_CourseVersionId_Open]
        ON [commerce].[CoursePurchases] ([StudentAccountId], [CourseVersionId])
        WHERE [Status] IN (1, 2);
END;
GO
