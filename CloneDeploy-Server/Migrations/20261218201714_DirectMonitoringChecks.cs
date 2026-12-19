using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class DirectMonitoringChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DirectCheckId",
                table: "MonitoringProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuiltInKey",
                table: "MonitorDefinitions",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfiles_DirectCheckId",
                table: "MonitoringProfiles",
                column: "DirectCheckId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_BuiltInKey",
                table: "MonitorDefinitions",
                column: "BuiltInKey",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MonitoringProfiles_MonitorDefinitions_DirectCheckId",
                table: "MonitoringProfiles",
                column: "DirectCheckId",
                principalTable: "MonitorDefinitions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Assigned checks remain ordinary definitions and profiles for the previous server.
            // Unused defaults would otherwise trip earlier migrations' unsupported-type guards.
            migrationBuilder.Sql("""
                DELETE FROM "MonitorDefinitions" m
                WHERE m."BuiltInKey" IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM "MonitoringProfileMonitors" a WHERE a."MonitorId" = m."Id")
                  AND NOT EXISTS (SELECT 1 FROM "MonitoringProfiles" p WHERE p."DirectCheckId" = m."Id");
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_MonitoringProfiles_MonitorDefinitions_DirectCheckId",
                table: "MonitoringProfiles");

            migrationBuilder.DropIndex(
                name: "IX_MonitoringProfiles_DirectCheckId",
                table: "MonitoringProfiles");

            migrationBuilder.DropIndex(
                name: "IX_MonitorDefinitions_BuiltInKey",
                table: "MonitorDefinitions");

            migrationBuilder.DropColumn(
                name: "DirectCheckId",
                table: "MonitoringProfiles");

            migrationBuilder.DropColumn(
                name: "BuiltInKey",
                table: "MonitorDefinitions");
        }
    }
}
