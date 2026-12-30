using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class DeviceAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "AccessTransaction",
                table: "Devices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // Use a constant backfill so PostgreSQL can upgrade existing fleets without a table rewrite.
            migrationBuilder.Sql("""ALTER TABLE "Devices" ALTER COLUMN "AccessTransaction" SET DEFAULT pg_current_xact_id()::text::bigint;""");

            migrationBuilder.AddColumn<long>(
                name: "AccessSnapshot",
                table: "DeviceGroups",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "DeviceAccessRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AppUserId = table.Column<int>(type: "integer", nullable: true),
                    AppUserGroupId = table.Column<int>(type: "integer", nullable: true),
                    IncludedGroups = table.Column<int[]>(type: "integer[]", nullable: false),
                    ExcludedGroups = table.Column<int[]>(type: "integer[]", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceAccessRules", x => x.Id);
                    table.CheckConstraint("CK_DeviceAccess_Owner", "num_nonnulls(\"AppUserId\", \"AppUserGroupId\") = 1");
                    table.ForeignKey(
                        name: "FK_DeviceAccessRules_AppUserGroups_AppUserGroupId",
                        column: x => x.AppUserGroupId,
                        principalTable: "AppUserGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeviceAccessRules_AppUsers_AppUserId",
                        column: x => x.AppUserId,
                        principalTable: "AppUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "DeviceGroups",
                keyColumn: "Id",
                keyValue: 1,
                column: "AccessSnapshot",
                value: 0L);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAccessRules_AppUserGroupId",
                table: "DeviceAccessRules",
                column: "AppUserGroupId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAccessRules_AppUserId",
                table: "DeviceAccessRules",
                column: "AppUserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeviceAccessRules");

            migrationBuilder.DropColumn(
                name: "AccessTransaction",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "AccessSnapshot",
                table: "DeviceGroups");
        }
    }
}
