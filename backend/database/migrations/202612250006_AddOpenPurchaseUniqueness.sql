-- Enforce one open purchase per student and course version at the database boundary.
IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE [name] = N'IX_CoursePurchases_StudentAccountId_CourseVersionId'
      AND [object_id] = OBJECT_ID(N'[commerce].[CoursePurchases]')
)
BEGIN
    CREATE UNIQUE INDEX [IX_CoursePurchases_StudentAccountId_CourseVersionId]
        ON [commerce].[CoursePurchases] ([StudentAccountId], [CourseVersionId])
        WHERE [Status] IN (1, 2);
END;
GO
