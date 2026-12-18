using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class MonitoringAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonitorIncidents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    DeviceName = table.Column<string>(type: "text", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    MonitorName = table.Column<string>(type: "text", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Severity = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: true),
                    StartedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ChangedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Retired = table.Column<bool>(type: "boolean", nullable: false),
                    AcknowledgedBy = table.Column<string>(type: "text", nullable: true),
                    Muted = table.Column<bool>(type: "boolean", nullable: false),
                    InMaintenance = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorIncidents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonitorMaintenance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    StartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Minutes = table.Column<int>(type: "integer", nullable: false),
                    Repeat = table.Column<int>(type: "integer", nullable: false),
                    ProfileIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    DeviceIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    GroupIds = table.Column<int[]>(type: "integer[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorMaintenance", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonitorNotificationRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Warning = table.Column<bool>(type: "boolean", nullable: false),
                    Critical = table.Column<bool>(type: "boolean", nullable: false),
                    Opened = table.Column<bool>(type: "boolean", nullable: false),
                    Escalated = table.Column<bool>(type: "boolean", nullable: false),
                    Recovered = table.Column<bool>(type: "boolean", nullable: false),
                    RepeatMinutes = table.Column<int>(type: "integer", nullable: false),
                    ProfileIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    RecipientGroupIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    Addresses = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorNotificationRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonitorEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Detail = table.Column<string>(type: "text", nullable: true),
                    Actor = table.Column<string>(type: "text", nullable: true),
                    Severity = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: true),
                    Pending = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonitorEvents_MonitorIncidents_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "MonitorIncidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitorDeliveries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventId = table.Column<long>(type: "bigint", nullable: false),
                    RuleId = table.Column<int>(type: "integer", nullable: false),
                    RuleRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    DueUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reminder = table.Column<int>(type: "integer", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Sending = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonitorDeliveries_MonitorEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "MonitorEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDeliveries_DueUtc",
                table: "MonitorDeliveries",
                column: "DueUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDeliveries_EventId_Address",
                table: "MonitorDeliveries",
                columns: new[] { "EventId", "Address" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorEvents_Id",
                table: "MonitorEvents",
                column: "Id",
                filter: "\"Pending\"");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorEvents_IncidentId_AtUtc",
                table: "MonitorEvents",
                columns: new[] { "IncidentId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_DeviceId_MonitorId",
                table: "MonitorIncidents",
                columns: new[] { "DeviceId", "MonitorId" },
                unique: true,
                filter: "\"ClosedUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_DeviceId_MonitorId_ChangedUtc",
                table: "MonitorIncidents",
                columns: new[] { "DeviceId", "MonitorId", "ChangedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_StartedUtc",
                table: "MonitorIncidents",
                column: "StartedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorMaintenance_Name",
                table: "MonitorMaintenance",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorNotificationRules_Name",
                table: "MonitorNotificationRules",
                column: "Name",
                unique: true);

            // Bring forward open phase 2 alerts without re-sending notifications.
            migrationBuilder.Sql("""
                INSERT INTO "MonitorIncidents" ("Id", "DeviceId", "DeviceName", "MonitorId", "MonitorName",
                    "Revision", "Severity", "StartedUtc", "ChangedUtc", "Retired", "Muted", "InMaintenance", "Value")
                SELECT gen_random_uuid(), a."DeviceId", d."Name", a."MonitorId", m."Name", a."Revision", a."Severity",
                    a."ObservedUtc", a."ObservedUtc", false, false, false,
                    (SELECT r."Average" FROM "MonitorReadings" r WHERE r."DeviceId"=a."DeviceId" AND r."MonitorId"=a."MonitorId"
                     AND r."ObservedUtc"=a."ObservedUtc" AND r."Current" IS NOT NULL LIMIT 1)
                FROM "ActiveMonitorAlerts" a JOIN "Devices" d ON d."Id"=a."DeviceId"
                    JOIN "MonitorDefinitions" m ON m."Id"=a."MonitorId";
                INSERT INTO "MonitorEvents" ("IncidentId", "AtUtc", "Kind", "Severity", "Value", "Pending")
                    SELECT "Id", "StartedUtc", 0, "Severity", "Value", false FROM "MonitorIncidents";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonitorDeliveries");

            migrationBuilder.DropTable(
                name: "MonitorMaintenance");

            migrationBuilder.DropTable(
                name: "MonitorNotificationRules");

            migrationBuilder.DropTable(
                name: "MonitorEvents");

            migrationBuilder.DropTable(
                name: "MonitorIncidents");
        }
    }
}
