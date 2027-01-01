using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace EduPlatform.Infrastructure.Persistence.Migrations;
[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010008_AddExceptionalRecoveryLegalHoldHistory")]
public sealed class AddExceptionalRecoveryLegalHoldHistory : Migration
{
 protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
CREATE TABLE [identity].[ExceptionalRecoveryLegalHoldEvents](
 [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_ExceptionalRecoveryLegalHoldEvents] PRIMARY KEY,
 [CaseId] uniqueidentifier NOT NULL,
 [ActorAdminAccountId] uniqueidentifier NOT NULL,
 [Action] int NOT NULL,
 [Reference] nvarchar(160) NULL,
 [OccurredAt] datetimeoffset(7) NOT NULL,
 CONSTRAINT [FK_RecoveryLegalHoldEvents_Case] FOREIGN KEY([CaseId]) REFERENCES [identity].[ExceptionalRecoveryCases]([Id]),
 CONSTRAINT [FK_RecoveryLegalHoldEvents_Admin] FOREIGN KEY([ActorAdminAccountId]) REFERENCES [identity].[AdminAccounts]([Id]),
 CONSTRAINT [CK_RecoveryLegalHoldEvents_Action] CHECK([Action] IN (1,2)),
 CONSTRAINT [CK_RecoveryLegalHoldEvents_Reference] CHECK(([Action]=1 AND [Reference] IS NOT NULL AND LEN([Reference]) BETWEEN 1 AND 160) OR ([Action]=2 AND [Reference] IS NULL))
);
CREATE INDEX [IX_RecoveryLegalHoldEvents_Case_Occurred] ON [identity].[ExceptionalRecoveryLegalHoldEvents]([CaseId],[OccurredAt]);
EXEC(N'CREATE OR ALTER TRIGGER [identity].[TR_RecoveryLegalHoldEvents_AppendOnly] ON [identity].[ExceptionalRecoveryLegalHoldEvents] AFTER UPDATE,DELETE AS
BEGIN SET NOCOUNT ON; THROW 51021,''Recovery legal-hold history is append-only.'',1; END;');
""");
 protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
DROP TRIGGER IF EXISTS [identity].[TR_RecoveryLegalHoldEvents_AppendOnly];
DROP TABLE IF EXISTS [identity].[ExceptionalRecoveryLegalHoldEvents];
""");
}
