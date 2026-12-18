using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class SnmpTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SnmpTemplateId",
                table: "NetworkTargets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HardwareJson",
                table: "NetworkCheckStates",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SnmpTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    PlanJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SnmpTemplates", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "SnmpTemplates",
                columns: new[] { "Id", "Name", "PlanJson" },
                values: new object[,]
                {
                    { -3, "FortiGate", "{\"CpuOid\":\"1.3.6.1.4.1.12356.101.4.1.3.0\",\"MemoryOid\":\"1.3.6.1.4.1.12356.101.4.1.4.0\"}" },
                    { -2, "Cisco IOS (index 1)", "{\"CpuOid\":\"1.3.6.1.4.1.9.9.109.1.1.1.1.8.1\",\"MemoryOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.5.1\",\"FreeOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.6.1\",\"Sensors\":true,\"Vlans\":true,\"Power\":true}" },
                    { -1, "Generic Switch", "{\"HostResources\":true,\"Sensors\":true,\"Vlans\":true,\"Power\":true}" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_SnmpTemplateId",
                table: "NetworkTargets",
                column: "SnmpTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_SnmpTemplates_Name",
                table: "SnmpTemplates",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_NetworkTargets_SnmpTemplates_SnmpTemplateId",
                table: "NetworkTargets",
                column: "SnmpTemplateId",
                principalTable: "SnmpTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_NetworkTargets_SnmpTemplates_SnmpTemplateId",
                table: "NetworkTargets");

            migrationBuilder.DropTable(
                name: "SnmpTemplates");

            migrationBuilder.DropIndex(
                name: "IX_NetworkTargets_SnmpTemplateId",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "SnmpTemplateId",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "HardwareJson",
                table: "NetworkCheckStates");
        }
    }
}
