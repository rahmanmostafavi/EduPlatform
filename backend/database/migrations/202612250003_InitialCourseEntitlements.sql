-- Durable course access grants.
IF OBJECT_ID(N'[commerce].[CourseEntitlements]', N'U') IS NULL
BEGIN
    CREATE TABLE [commerce].[CourseEntitlements]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [CoursePurchaseId] UNIQUEIDENTIFIER NOT NULL,
        [StudentAccountId] UNIQUEIDENTIFIER NOT NULL,
        [CourseId] UNIQUEIDENTIFIER NOT NULL,
        [CourseVersionId] UNIQUEIDENTIFIER NOT NULL,
        [GrantedAt] DATETIMEOFFSET NOT NULL,
        CONSTRAINT [PK_CourseEntitlements] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CourseEntitlements_CoursePurchases]
            FOREIGN KEY ([CoursePurchaseId]) REFERENCES [commerce].[CoursePurchases] ([Id]),
        CONSTRAINT [FK_CourseEntitlements_StudentAccounts]
            FOREIGN KEY ([StudentAccountId]) REFERENCES [identity].[StudentAccounts] ([Id]),
        CONSTRAINT [FK_CourseEntitlements_Courses]
            FOREIGN KEY ([CourseId]) REFERENCES [content].[Courses] ([Id]),
        CONSTRAINT [FK_CourseEntitlements_CourseVersions]
            FOREIGN KEY ([CourseVersionId]) REFERENCES [content].[CourseVersions] ([Id])
    );

    CREATE UNIQUE INDEX [IX_CourseEntitlements_CoursePurchaseId]
        ON [commerce].[CourseEntitlements] ([CoursePurchaseId]);
    CREATE UNIQUE INDEX [IX_CourseEntitlements_StudentAccountId_CourseVersionId]
        ON [commerce].[CourseEntitlements] ([StudentAccountId], [CourseVersionId]);
    CREATE INDEX [IX_CourseEntitlements_StudentAccountId_CourseId]
        ON [commerce].[CourseEntitlements] ([StudentAccountId], [CourseId]);
END;
GO
