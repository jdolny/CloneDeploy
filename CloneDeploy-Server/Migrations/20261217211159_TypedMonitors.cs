using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class TypedMonitors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn("Metric", "MonitorDefinitions", "Type");
            migrationBuilder.Sql("""
                ALTER TABLE "MonitorDefinitions" ADD COLUMN "SettingsJson" jsonb;
                UPDATE "MonitorDefinitions" SET "SettingsJson" = jsonb_build_object(
                    'warningPercent', "WarningPercent", 'criticalPercent', "CriticalPercent",
                    'recoveryPercent', "RecoveryPercent", 'durationSeconds', "DurationSeconds",
                    'recoverySeconds', "RecoverySeconds");
                ALTER TABLE "MonitorDefinitions"
                    ALTER COLUMN "SettingsJson" SET NOT NULL,
                    DROP COLUMN "WarningPercent", DROP COLUMN "CriticalPercent", DROP COLUMN "RecoveryPercent",
                    DROP COLUMN "DurationSeconds", DROP COLUMN "RecoverySeconds";
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "MonitorDefinitions" WHERE "Type" NOT BETWEEN 1 AND 4) THEN
                        RAISE EXCEPTION 'The previous schema only supports percentage monitors. Remove other monitor types before rollback.';
                    END IF;
                END $$;
                ALTER TABLE "MonitorDefinitions"
                    ADD COLUMN "WarningPercent" integer, ADD COLUMN "CriticalPercent" integer,
                    ADD COLUMN "RecoveryPercent" integer, ADD COLUMN "DurationSeconds" integer, ADD COLUMN "RecoverySeconds" integer;
                UPDATE "MonitorDefinitions" SET
                    "WarningPercent" = ("SettingsJson"->>'warningPercent')::integer,
                    "CriticalPercent" = ("SettingsJson"->>'criticalPercent')::integer,
                    "RecoveryPercent" = ("SettingsJson"->>'recoveryPercent')::integer,
                    "DurationSeconds" = ("SettingsJson"->>'durationSeconds')::integer,
                    "RecoverySeconds" = ("SettingsJson"->>'recoverySeconds')::integer;
                ALTER TABLE "MonitorDefinitions"
                    ALTER COLUMN "WarningPercent" SET NOT NULL, ALTER COLUMN "CriticalPercent" SET NOT NULL,
                    ALTER COLUMN "RecoveryPercent" SET NOT NULL, ALTER COLUMN "DurationSeconds" SET NOT NULL,
                    ALTER COLUMN "RecoverySeconds" SET NOT NULL, DROP COLUMN "SettingsJson";
                """);
            migrationBuilder.RenameColumn("Type", "MonitorDefinitions", "Metric");
        }
    }
}
