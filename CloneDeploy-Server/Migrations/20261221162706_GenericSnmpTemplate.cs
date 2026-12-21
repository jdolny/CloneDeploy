using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class GenericSnmpTemplate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A site may already have a custom template with this case-insensitive name.
            migrationBuilder.Sql("""
                DO $template$
                DECLARE
                    label citext := 'Generic SNMP';
                    suffix integer := 0;
                BEGIN
                    WHILE EXISTS (SELECT 1 FROM "SnmpTemplates" WHERE "Name" = label) LOOP
                        suffix := suffix + 1;
                        label := 'Generic SNMP (built-in ' || suffix || ')';
                    END LOOP;
                    INSERT INTO "SnmpTemplates" ("Id", "Name", "PlanJson")
                    VALUES (-4, label, '{"HostResources":true,"Sensors":true}');
                END $template$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "NetworkTargets" SET "SnmpTemplateId" = NULL, "Inherit" = "Inherit" & ~2
                WHERE "SnmpTemplateId" = -4;
                UPDATE "MonitoringProfiles" SET "DefaultTemplateId" = NULL WHERE "DefaultTemplateId" = -4;
                """);
            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -4);
        }
    }
}
