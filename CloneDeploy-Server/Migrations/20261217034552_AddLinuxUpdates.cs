using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class AddLinuxUpdates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LinuxUpdateActions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Guid = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Mode = table.Column<int>(type: "integer", nullable: false),
                    Packages = table.Column<string>(type: "text", nullable: false),
                    Exclusions = table.Column<string>(type: "text", nullable: false),
                    Refresh = table.Column<bool>(type: "boolean", nullable: false),
                    Timeout = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LinuxUpdateActions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LinuxUpdateActions_ActionReferences_Guid",
                        column: x => x.Guid,
                        principalTable: "ActionReferences",
                        principalColumn: "ActionGuid",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LinuxUpdateStates",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    LastScanUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastInstallUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Available = table.Column<int>(type: "integer", nullable: true),
                    Security = table.Column<int>(type: "integer", nullable: true),
                    RebootRequired = table.Column<bool>(type: "boolean", nullable: true),
                    Success = table.Column<bool>(type: "boolean", nullable: false),
                    Manager = table.Column<string>(type: "text", nullable: false),
                    PendingJson = table.Column<string>(type: "jsonb", nullable: false),
                    HistoryJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LinuxUpdateStates", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_LinuxUpdateStates_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LinuxUpdateActions_Guid",
                table: "LinuxUpdateActions",
                column: "Guid",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LinuxUpdateActions");

            migrationBuilder.DropTable(
                name: "LinuxUpdateStates");
        }
    }
}
