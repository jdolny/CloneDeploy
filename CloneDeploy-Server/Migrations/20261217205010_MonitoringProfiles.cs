using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class MonitoringProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonitorDefinitions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Metric = table.Column<int>(type: "integer", nullable: false),
                    SampleSeconds = table.Column<int>(type: "integer", nullable: false),
                    WarningPercent = table.Column<int>(type: "integer", nullable: false),
                    CriticalPercent = table.Column<int>(type: "integer", nullable: false),
                    DurationSeconds = table.Column<int>(type: "integer", nullable: false),
                    RecoveryPercent = table.Column<int>(type: "integer", nullable: false),
                    RecoverySeconds = table.Column<int>(type: "integer", nullable: false),
                    Reporting = table.Column<int>(type: "integer", nullable: false),
                    HistoryMinutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonitoringProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Platforms = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonitoringProfileDevices",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    ProfileId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProfileDevices", x => new { x.DeviceId, x.ProfileId });
                    table.ForeignKey(
                        name: "FK_MonitoringProfileDevices_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MonitoringProfileDevices_MonitoringProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "MonitoringProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitoringProfileGroups",
                columns: table => new
                {
                    GroupId = table.Column<int>(type: "integer", nullable: false),
                    ProfileId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProfileGroups", x => new { x.GroupId, x.ProfileId });
                    table.ForeignKey(
                        name: "FK_MonitoringProfileGroups_DeviceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "DeviceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MonitoringProfileGroups_MonitoringProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "MonitoringProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitoringProfileMonitors",
                columns: table => new
                {
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    ProfileId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProfileMonitors", x => new { x.MonitorId, x.ProfileId });
                    table.ForeignKey(
                        name: "FK_MonitoringProfileMonitors_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonitoringProfileMonitors_MonitoringProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "MonitoringProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_Name",
                table: "MonitorDefinitions",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfileDevices_ProfileId",
                table: "MonitoringProfileDevices",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfileGroups_ProfileId",
                table: "MonitoringProfileGroups",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfileMonitors_ProfileId",
                table: "MonitoringProfileMonitors",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfiles_Name",
                table: "MonitoringProfiles",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonitoringProfileDevices");

            migrationBuilder.DropTable(
                name: "MonitoringProfileGroups");

            migrationBuilder.DropTable(
                name: "MonitoringProfileMonitors");

            migrationBuilder.DropTable(
                name: "MonitorDefinitions");

            migrationBuilder.DropTable(
                name: "MonitoringProfiles");
        }
    }
}
