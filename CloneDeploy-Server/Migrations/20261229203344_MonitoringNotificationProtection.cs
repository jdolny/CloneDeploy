using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class MonitoringNotificationProtection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Flapping",
                table: "MonitorIncidents",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "StabilizedUtc",
                table: "MonitorIncidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryAddress",
                table: "MonitorEvents",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MonitoringProtection",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    DetectFlapping = table.Column<bool>(type: "boolean", nullable: false),
                    Occurrences = table.Column<int>(type: "integer", nullable: false),
                    WindowMinutes = table.Column<int>(type: "integer", nullable: false),
                    StableMinutes = table.Column<int>(type: "integer", nullable: false),
                    LimitEmail = table.Column<bool>(type: "boolean", nullable: false),
                    EmailLimit = table.Column<int>(type: "integer", nullable: false),
                    EmailWindowMinutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProtection", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "MonitoringProtection",
                columns: new[] { "Id", "DetectFlapping", "EmailLimit", "EmailWindowMinutes", "LimitEmail", "Occurrences", "Revision", "StableMinutes", "WindowMinutes" },
                values: new object[] { 1, true, 20, 10, false, 3, new Guid("00000000-0000-0000-0000-000000000000"), 30, 15 });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_ChangedUtc",
                table: "MonitorIncidents",
                column: "ChangedUtc",
                filter: "\"Flapping\"");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorEvents_AtUtc",
                table: "MonitorEvents",
                column: "AtUtc",
                filter: "\"DeliveryAddress\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonitoringProtection");

            migrationBuilder.DropIndex(
                name: "IX_MonitorIncidents_ChangedUtc",
                table: "MonitorIncidents");

            migrationBuilder.DropIndex(
                name: "IX_MonitorEvents_AtUtc",
                table: "MonitorEvents");

            migrationBuilder.DropColumn(
                name: "Flapping",
                table: "MonitorIncidents");

            migrationBuilder.DropColumn(
                name: "StabilizedUtc",
                table: "MonitorIncidents");

            migrationBuilder.DropColumn(
                name: "DeliveryAddress",
                table: "MonitorEvents");
        }
    }
}
