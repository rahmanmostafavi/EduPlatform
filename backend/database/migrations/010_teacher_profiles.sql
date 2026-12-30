-- Public teacher profile records and preservation of existing course owner IDs.
-- Apply after the existing course-content schema migration.
IF SCHEMA_ID(N'identity') IS NULL EXEC(N'CREATE SCHEMA [identity]');
GO

IF OBJECT_ID(N'[identity].[TeacherProfiles]', N'U') IS NULL
BEGIN
    CREATE TABLE [identity].[TeacherProfiles]
    (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [DisplayName] NVARCHAR(120) NULL,
        [Bio] NVARCHAR(2000) NULL,
        [AvatarReference] NVARCHAR(500) NULL,
        [IsPubliclyVisible] BIT NOT NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL,
        [UpdatedAt] DATETIMEOFFSET NOT NULL,
        CONSTRAINT [PK_TeacherProfiles] PRIMARY KEY ([Id])
    );

    INSERT INTO [identity].[TeacherProfiles]
        ([Id], [DisplayName], [Bio], [AvatarReference], [IsPubliclyVisible], [CreatedAt], [UpdatedAt])
    SELECT DISTINCT [OwnerTeacherId], NULL, NULL, NULL, 0, SYSUTCDATETIME(), SYSUTCDATETIME()
    FROM [content].[Courses];

    CREATE INDEX [IX_TeacherProfiles_IsPubliclyVisible_DisplayName]
        ON [identity].[TeacherProfiles] ([IsPubliclyVisible], [DisplayName]);

    ALTER TABLE [content].[Courses]
        ADD CONSTRAINT [FK_Courses_TeacherProfiles_OwnerTeacherId]
        FOREIGN KEY ([OwnerTeacherId]) REFERENCES [identity].[TeacherProfiles] ([Id]);
END;
GO
