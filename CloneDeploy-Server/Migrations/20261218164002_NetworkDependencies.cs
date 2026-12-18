using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class NetworkDependencies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeviceType",
                table: "NetworkTargets",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "NetworkDependencies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ParentId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    TargetId = table.Column<int>(type: "integer", nullable: true),
                    DeviceId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkDependencies", x => x.Id);
                    table.CheckConstraint("CK_NetworkDependencies_Child", "num_nonnulls(\"TargetId\", \"DeviceId\") = 1 AND \"ParentId\" IS DISTINCT FROM \"TargetId\" ");
                    table.ForeignKey(
                        name: "FK_NetworkDependencies_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NetworkDependencies_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkDependencies_NetworkTargets_ParentId",
                        column: x => x.ParentId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkDependencies_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDependencies_DeviceId_ParentId",
                table: "NetworkDependencies",
                columns: new[] { "DeviceId", "ParentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDependencies_MonitorId",
                table: "NetworkDependencies",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDependencies_ParentId",
                table: "NetworkDependencies",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDependencies_TargetId_ParentId",
                table: "NetworkDependencies",
                columns: new[] { "TargetId", "ParentId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NetworkDependencies");

            migrationBuilder.DropColumn(
                name: "DeviceType",
                table: "NetworkTargets");
        }
    }
}
