using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class SecurityChecksAndRemediation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CheckType",
                table: "MonitorIncidents",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PendingRemediation",
                table: "MonitorIncidents",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "MonitorIncidents" AS i SET "CheckType" = m."Type"
                FROM "MonitorDefinitions" AS m WHERE m."Id" = i."MonitorId" AND i."DeviceId" > 0;
                """);

            migrationBuilder.CreateTable(
                name: "DetectionTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    SettingsJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DetectionTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeviceRemediations",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceGuid = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionGuid = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentHash = table.Column<string>(type: "text", nullable: false),
                    Automatic = table.Column<bool>(type: "boolean", nullable: false),
                    ApprovedById = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceRemediations", x => new { x.DeviceId, x.MonitorId });
                    table.ForeignKey(
                        name: "FK_DeviceRemediations_AppUsers_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "AppUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceRemediations_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceRemediations_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_PendingRemediation",
                table: "MonitorIncidents",
                column: "PendingRemediation",
                filter: "\"PendingRemediation\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DetectionTemplates_Type_Name",
                table: "DetectionTemplates",
                columns: new[] { "Type", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceRemediations_ApprovedById",
                table: "DeviceRemediations",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceRemediations_MonitorId",
                table: "DeviceRemediations",
                column: "MonitorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DetectionTemplates");

            migrationBuilder.DropTable(
                name: "DeviceRemediations");

            migrationBuilder.DropIndex(
                name: "IX_MonitorIncidents_PendingRemediation",
                table: "MonitorIncidents");

            migrationBuilder.DropColumn(
                name: "CheckType",
                table: "MonitorIncidents");

            migrationBuilder.DropColumn(
                name: "PendingRemediation",
                table: "MonitorIncidents");
        }
    }
}
