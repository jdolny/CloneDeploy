using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class AutomaticSnmpCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutomaticSnmp",
                table: "MonitorDefinitions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                DO $auto$
                DECLARE device record; mid int; pid int;
                BEGIN
                    FOR device IN
                        SELECT n."Id" FROM "NetworkTargets" n
                        WHERE NOT n."IsService" AND n."SnmpCredentialId" IS NOT NULL AND NOT EXISTS (
                            SELECT 1 FROM "NetworkTargetProfiles" t
                            JOIN "MonitoringProfiles" p ON p."Id" = t."ProfileId"
                            JOIN "MonitoringProfileMonitors" x ON x."ProfileId" = p."Id"
                            JOIN "MonitorDefinitions" m ON m."Id" = x."MonitorId"
                            WHERE t."TargetId" = n."Id" AND p."Enabled" AND p."Network" AND m."Type" = 606
                              AND (p."DirectCheckId" IS NOT NULL OR NOT (m."Id" = ANY(n."ExcludedChecks"))))
                    LOOP
                        INSERT INTO "MonitorDefinitions" ("Name", "Revision", "Type", "SettingsJson", "Local",
                            "ServiceOnly", "AutomaticSnmp", "SampleSeconds", "HistoryMinutes", "Reporting")
                        VALUES ('SNMP system', gen_random_uuid(), 606, '{"port":161,"timeoutSeconds":15,"retries":1}',
                            true, false, true, 300, 5, 0) RETURNING "Id" INTO mid;
                        INSERT INTO "MonitoringProfiles" ("Name", "Revision", "Enabled", "Network", "Platforms", "DirectCheckId")
                        VALUES ('SNMP ' || gen_random_uuid()::text, gen_random_uuid(), true, true, 7, mid)
                        RETURNING "Id" INTO pid;
                        INSERT INTO "MonitoringProfileMonitors" ("ProfileId", "MonitorId") VALUES (pid, mid);
                        INSERT INTO "NetworkTargetProfiles" ("TargetId", "ProfileId") VALUES (device."Id", pid);
                    END LOOP;
                END $auto$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "NetworkTargetProfiles" t USING "MonitoringProfiles" p, "MonitorDefinitions" m
                WHERE t."ProfileId" = p."Id" AND p."DirectCheckId" = m."Id" AND m."AutomaticSnmp";
                DELETE FROM "MonitoringProfiles" p USING "MonitorDefinitions" m
                WHERE p."DirectCheckId" = m."Id" AND m."AutomaticSnmp";
                DELETE FROM "MonitorDefinitions" WHERE "AutomaticSnmp";
                """);

            migrationBuilder.DropColumn(
                name: "AutomaticSnmp",
                table: "MonitorDefinitions");
        }
    }
}
