using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class NetworkMonitoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Network",
                table: "MonitoringProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "NetworkProbes",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    MissingSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConfirmedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkProbes", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_NetworkProbes_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NetworkTargets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    CheckRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    ProbeId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkTargets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NetworkTargets_NetworkProbes_ProbeId",
                        column: x => x.ProbeId,
                        principalTable: "NetworkProbes",
                        principalColumn: "DeviceId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NetworkCheckStates",
                columns: table => new
                {
                    TargetId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    TargetRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    NextUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Lease = table.Column<Guid>(type: "uuid", nullable: false),
                    Healthy = table.Column<bool>(type: "boolean", nullable: true),
                    SinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CheckedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Detail = table.Column<string>(type: "text", nullable: true),
                    Milliseconds = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkCheckStates", x => new { x.TargetId, x.MonitorId });
                    table.ForeignKey(
                        name: "FK_NetworkCheckStates_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NetworkCheckStates_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NetworkSamples",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TargetId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    TargetRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Milliseconds = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkSamples", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NetworkSamples_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NetworkSamples_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NetworkTargetProfiles",
                columns: table => new
                {
                    ProfileId = table.Column<int>(type: "integer", nullable: false),
                    TargetId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkTargetProfiles", x => new { x.ProfileId, x.TargetId });
                    table.ForeignKey(
                        name: "FK_NetworkTargetProfiles_MonitoringProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "MonitoringProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkTargetProfiles_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NetworkCheckStates_MonitorId",
                table: "NetworkCheckStates",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkCheckStates_NextUtc",
                table: "NetworkCheckStates",
                column: "NextUtc");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkSamples_AtUtc",
                table: "NetworkSamples",
                column: "AtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkSamples_MonitorId",
                table: "NetworkSamples",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkSamples_TargetId_MonitorId_AtUtc",
                table: "NetworkSamples",
                columns: new[] { "TargetId", "MonitorId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargetProfiles_TargetId",
                table: "NetworkTargetProfiles",
                column: "TargetId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_Name",
                table: "NetworkTargets",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_ProbeId",
                table: "NetworkTargets",
                column: "ProbeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NetworkCheckStates");

            migrationBuilder.DropTable(
                name: "NetworkSamples");

            migrationBuilder.DropTable(
                name: "NetworkTargetProfiles");

            migrationBuilder.DropTable(
                name: "NetworkTargets");

            migrationBuilder.DropTable(
                name: "NetworkProbes");

            migrationBuilder.DropColumn(
                name: "Network",
                table: "MonitoringProfiles");
        }
    }
}
