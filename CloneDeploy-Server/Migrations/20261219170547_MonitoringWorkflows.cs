using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class MonitoringWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int[]>(
                name: "ExcludedChecks",
                table: "NetworkTargets",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "ARRAY[]::integer[]");

            migrationBuilder.AddColumn<int>(
                name: "Inherit",
                table: "NetworkTargets",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsService",
                table: "NetworkTargets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "DefaultCredentialId",
                table: "MonitoringProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefaultDeviceType",
                table: "MonitoringProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefaultPort",
                table: "MonitoringProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefaultTemplateId",
                table: "MonitoringProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ServiceOnly",
                table: "MonitorDefinitions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Keep the original check and target IDs for history, dependencies and notifications.
            migrationBuilder.Sql("""
                UPDATE "NetworkTargets" n SET "IsService" = TRUE
                WHERE n."DeviceType" = 0 AND n."SnmpCredentialId" IS NULL AND n."SnmpTemplateId" IS NULL
                  AND (SELECT COUNT(*) FROM "NetworkTargetProfiles" a WHERE a."TargetId" = n."Id") = 1
                  AND EXISTS (SELECT 1 FROM "NetworkTargetProfiles" a
                    JOIN "MonitoringProfiles" p ON p."Id" = a."ProfileId"
                    JOIN "MonitorDefinitions" m ON m."Id" = p."DirectCheckId"
                    WHERE a."TargetId" = n."Id" AND p."Network" AND m."Type" BETWEEN 600 AND 605);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfiles_DefaultCredentialId",
                table: "MonitoringProfiles",
                column: "DefaultCredentialId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfiles_DefaultTemplateId",
                table: "MonitoringProfiles",
                column: "DefaultTemplateId");

            migrationBuilder.AddForeignKey(
                name: "FK_MonitoringProfiles_ManagedCredentials_DefaultCredentialId",
                table: "MonitoringProfiles",
                column: "DefaultCredentialId",
                principalTable: "ManagedCredentials",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MonitoringProfiles_SnmpTemplates_DefaultTemplateId",
                table: "MonitoringProfiles",
                column: "DefaultTemplateId",
                principalTable: "SnmpTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MonitoringProfiles_ManagedCredentials_DefaultCredentialId",
                table: "MonitoringProfiles");

            migrationBuilder.DropForeignKey(
                name: "FK_MonitoringProfiles_SnmpTemplates_DefaultTemplateId",
                table: "MonitoringProfiles");

            migrationBuilder.DropIndex(
                name: "IX_MonitoringProfiles_DefaultCredentialId",
                table: "MonitoringProfiles");

            migrationBuilder.DropIndex(
                name: "IX_MonitoringProfiles_DefaultTemplateId",
                table: "MonitoringProfiles");

            migrationBuilder.DropColumn(
                name: "ExcludedChecks",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "Inherit",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "IsService",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "DefaultCredentialId",
                table: "MonitoringProfiles");

            migrationBuilder.DropColumn(
                name: "DefaultDeviceType",
                table: "MonitoringProfiles");

            migrationBuilder.DropColumn(
                name: "DefaultPort",
                table: "MonitoringProfiles");

            migrationBuilder.DropColumn(
                name: "DefaultTemplateId",
                table: "MonitoringProfiles");

            migrationBuilder.DropColumn(
                name: "ServiceOnly",
                table: "MonitorDefinitions");
        }
    }
}
