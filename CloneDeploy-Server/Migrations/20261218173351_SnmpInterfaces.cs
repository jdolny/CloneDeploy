using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class SnmpInterfaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NetworkInterfaceSnapshots",
                columns: table => new
                {
                    TargetId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    TargetRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    CollectedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Payload = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkInterfaceSnapshots", x => new { x.TargetId, x.MonitorId });
                    table.ForeignKey(
                        name: "FK_NetworkInterfaceSnapshots_NetworkCheckStates_TargetId_Monit~",
                        columns: x => new { x.TargetId, x.MonitorId },
                        principalTable: "NetworkCheckStates",
                        principalColumns: new[] { "TargetId", "MonitorId" },
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NetworkInterfaceSnapshots");
        }
    }
}
