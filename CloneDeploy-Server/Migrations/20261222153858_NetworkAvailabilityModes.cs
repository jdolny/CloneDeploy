using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class NetworkAvailabilityModes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "OfflineAlerts",
                table: "NetworkTargets",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "AutomaticPing",
                table: "MonitorDefinitions",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "NetworkTargets" SET "AvailabilityCheckId" = NULL WHERE "AvailabilityCheckId" < 0;
                DELETE FROM "NetworkTargetProfiles" t USING "MonitoringProfiles" p, "MonitorDefinitions" m
                WHERE t."ProfileId" = p."Id" AND p."DirectCheckId" = m."Id" AND m."AutomaticPing"
                    AND NOT EXISTS (SELECT 1 FROM "NetworkDependencies" d WHERE d."MonitorId" = m."Id");
                DELETE FROM "MonitoringProfiles" p USING "MonitorDefinitions" m
                WHERE p."DirectCheckId" = m."Id" AND m."AutomaticPing"
                    AND NOT EXISTS (SELECT 1 FROM "NetworkTargetProfiles" t WHERE t."ProfileId" = p."Id");
                DELETE FROM "MonitorDefinitions" m WHERE m."AutomaticPing"
                    AND NOT EXISTS (SELECT 1 FROM "NetworkDependencies" d WHERE d."MonitorId" = m."Id");
                """);
            migrationBuilder.DropColumn(
                name: "OfflineAlerts",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "AutomaticPing",
                table: "MonitorDefinitions");
        }
    }
}
