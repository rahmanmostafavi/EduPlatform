using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612250007_InitialAdminRbac")]
public sealed class InitialAdminRbac : Migration
{
    private static readonly Guid SuperAdminRoleId = Guid.Parse("2f75cb0e-caf0-4b9e-9f1a-8d5f9e2f5a01");

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdminRoles", schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                NormalizedName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                IsSystem = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_AdminRoles", x => x.Id));

        migrationBuilder.CreateTable(
            name: "AdminPermissions", schema: "identity",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_AdminPermissions", x => x.Code));

        migrationBuilder.CreateTable(
            name: "AdminAccountRoles", schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AdminAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AssignedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                AssignedByAdminAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminAccountRoles", x => x.Id);
                table.ForeignKey(
                    name: "FK_AdminAccountRoles_AdminAccounts_AdminAccountId",
                    column: x => x.AdminAccountId,
                    principalSchema: "identity",
                    principalTable: "AdminAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AdminAccountRoles_AdminAccounts_AssignedByAdminAccountId",
                    column: x => x.AssignedByAdminAccountId,
                    principalSchema: "identity",
                    principalTable: "AdminAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AdminAccountRoles_AdminRoles_RoleId",
                    column: x => x.RoleId,
                    principalSchema: "identity",
                    principalTable: "AdminRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AdminRolePermissions", schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PermissionCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                GrantedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                GrantedByAdminAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminRolePermissions", x => x.Id);
                table.ForeignKey(
                    name: "FK_AdminRolePermissions_AdminPermissions_PermissionCode",
                    column: x => x.PermissionCode,
                    principalSchema: "identity",
                    principalTable: "AdminPermissions",
                    principalColumn: "Code",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AdminRolePermissions_AdminRoles_RoleId",
                    column: x => x.RoleId,
                    principalSchema: "identity",
                    principalTable: "AdminRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AdminRolePermissions_AdminAccounts_GrantedByAdminAccountId",
                    column: x => x.GrantedByAdminAccountId,
                    principalSchema: "identity",
                    principalTable: "AdminAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_AdminRoles_NormalizedName", "AdminRoles", "NormalizedName", schema: "identity", unique: true);
        migrationBuilder.CreateIndex("IX_AdminAccountRoles_AdminAccountId_RoleId", "AdminAccountRoles",
            new[] { "AdminAccountId", "RoleId" }, schema: "identity", unique: true, filter: "[RevokedAt] IS NULL");
        migrationBuilder.CreateIndex("IX_AdminAccountRoles_RoleId_RevokedAt", "AdminAccountRoles",
            new[] { "RoleId", "RevokedAt" }, schema: "identity");
        migrationBuilder.CreateIndex("IX_AdminAccountRoles_AssignedByAdminAccountId", "AdminAccountRoles",
            "AssignedByAdminAccountId", schema: "identity");
        migrationBuilder.CreateIndex("IX_AdminRolePermissions_RoleId_PermissionCode", "AdminRolePermissions",
            new[] { "RoleId", "PermissionCode" }, schema: "identity", unique: true, filter: "[RevokedAt] IS NULL");
        migrationBuilder.CreateIndex("IX_AdminRolePermissions_PermissionCode", "AdminRolePermissions",
            "PermissionCode", schema: "identity");
        migrationBuilder.CreateIndex("IX_AdminRolePermissions_GrantedByAdminAccountId", "AdminRolePermissions",
            "GrantedByAdminAccountId", schema: "identity");

        migrationBuilder.InsertData(
            table: "AdminRoles", schema: "identity",
            columns: new[] { "Id", "Name", "NormalizedName", "Description", "IsSystem", "CreatedAt" },
            values: new object[] { SuperAdminRoleId, "SuperAdmin", "SUPERADMIN",
                "Built-in system role assigned only by the controlled initial administrator bootstrap.", true,
                new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero) });

        migrationBuilder.InsertData(
            table: "AdminPermissions", schema: "identity",
            columns: new[] { "Code", "Description", "CreatedAt" },
            values: new object[] { "*", "Reserved wildcard permission for the initial system owner role.",
                new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero) });

        migrationBuilder.InsertData(
            table: "AdminRolePermissions", schema: "identity",
            columns: new[] { "Id", "RoleId", "PermissionCode", "GrantedAt", "GrantedByAdminAccountId", "RevokedAt" },
            values: new object[] { Guid.Parse("d1b72c2c-9e68-4d89-82b7-5bda40a2b803"), SuperAdminRoleId, "*",
                new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero), null!, null! });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AdminAccountRoles", schema: "identity");
        migrationBuilder.DropTable(name: "AdminRolePermissions", schema: "identity");
        migrationBuilder.DropTable(name: "AdminPermissions", schema: "identity");
        migrationBuilder.DropTable(name: "AdminRoles", schema: "identity");
    }
}
