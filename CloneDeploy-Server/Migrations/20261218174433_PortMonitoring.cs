using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class PortMonitoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PortWatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TargetId = table.Column<int>(type: "integer", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    SnmpPort = table.Column<int>(type: "integer", nullable: false),
                    Index = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    InterfaceType = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Lease = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    IntervalSeconds = table.Column<int>(type: "integer", nullable: false),
                    SettingsJson = table.Column<string>(type: "text", nullable: false),
                    NextUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ObservedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReadingJson = table.Column<string>(type: "text", nullable: true),
                    InBps = table.Column<double>(type: "double precision", nullable: true),
                    OutBps = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortWatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PortWatches_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PortAlertRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WatchId = table.Column<int>(type: "integer", nullable: false),
                    Condition = table.Column<int>(type: "integer", nullable: false),
                    SinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CriticalSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortAlertRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PortAlertRules_PortWatches_WatchId",
                        column: x => x.WatchId,
                        principalTable: "PortWatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PortSamples",
                columns: table => new
                {
                    WatchId = table.Column<int>(type: "integer", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    InBps = table.Column<double>(type: "double precision", nullable: false),
                    OutBps = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortSamples", x => new { x.WatchId, x.AtUtc });
                    table.ForeignKey(
                        name: "FK_PortSamples_PortWatches_WatchId",
                        column: x => x.WatchId,
                        principalTable: "PortWatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PortAlertRules_WatchId_Condition",
                table: "PortAlertRules",
                columns: new[] { "WatchId", "Condition" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PortSamples_AtUtc",
                table: "PortSamples",
                column: "AtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PortWatches_NextUtc",
                table: "PortWatches",
                column: "NextUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PortWatches_TargetId_Address_SnmpPort_Index_Name_InterfaceT~",
                table: "PortWatches",
                columns: new[] { "TargetId", "Address", "SnmpPort", "Index", "Name", "InterfaceType" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PortAlertRules");

            migrationBuilder.DropTable(
                name: "PortSamples");

            migrationBuilder.DropTable(
                name: "PortWatches");
        }
    }
}
