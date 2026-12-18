using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class CiscoHardwareDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -2,
                column: "PlanJson",
                value: "{\"Cisco\":true,\"CpuOid\":\"1.3.6.1.4.1.9.9.109.1.1.1.1.8.1\",\"MemoryOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.5.1\",\"FreeOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.6.1\",\"Sensors\":true,\"Vlans\":true,\"Power\":true}");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -2,
                column: "PlanJson",
                value: "{\"CpuOid\":\"1.3.6.1.4.1.9.9.109.1.1.1.1.8.1\",\"MemoryOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.5.1\",\"FreeOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.6.1\",\"Sensors\":true,\"Vlans\":true,\"Power\":true}");
        }
    }
}
