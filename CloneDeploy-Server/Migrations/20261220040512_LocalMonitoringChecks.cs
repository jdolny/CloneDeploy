using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class LocalMonitoringChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MonitorDefinitions_Name",
                table: "MonitorDefinitions");

            migrationBuilder.AddColumn<bool>(
                name: "Local",
                table: "MonitorDefinitions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_Name",
                table: "MonitorDefinitions",
                column: "Name",
                unique: true,
                filter: "\"Local\" = FALSE");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MonitorDefinitions_Name",
                table: "MonitorDefinitions");

            migrationBuilder.Sql("""
                UPDATE "MonitorDefinitions" AS m
                SET "Name" = left(m."Name"::text, 150) || ' (' || gen_random_uuid()::text || ')'
                WHERE m."Local" AND EXISTS (
                    SELECT 1 FROM "MonitorDefinitions" other WHERE other."Id" <> m."Id" AND other."Name" = m."Name"
                )
                """);

            migrationBuilder.DropColumn(
                name: "Local",
                table: "MonitorDefinitions");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_Name",
                table: "MonitorDefinitions",
                column: "Name",
                unique: true);
        }
    }
}
