using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class AddRebootCoordinationGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RebootCoordinationGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    RequireAllOtherMembers = table.Column<bool>(type: "boolean", nullable: false),
                    MinimumAvailablePeers = table.Column<int>(type: "integer", nullable: false),
                    CheckinFreshnessMinutes = table.Column<int>(type: "integer", nullable: false),
                    StabilizationMinutes = table.Column<int>(type: "integer", nullable: false),
                    RecoveryTimeoutMinutes = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RebootCoordinationGroups", x => x.Id);
                    table.CheckConstraint("CK_RebootCoordinationGroups_Peers", "\"MinimumAvailablePeers\" >= 1");
                    table.CheckConstraint("CK_RebootCoordinationGroups_Timing", "\"CheckinFreshnessMinutes\" BETWEEN 1 AND 60 AND \"StabilizationMinutes\" BETWEEN 1 AND 60 AND \"RecoveryTimeoutMinutes\" BETWEEN 5 AND 1440 AND \"RecoveryTimeoutMinutes\" > \"StabilizationMinutes\"");
                });

            migrationBuilder.CreateTable(
                name: "RebootCoordinationMembers",
                columns: table => new
                {
                    GroupId = table.Column<int>(type: "integer", nullable: false),
                    DeviceId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RebootCoordinationMembers", x => new { x.GroupId, x.DeviceId });
                    table.ForeignKey(
                        name: "FK_RebootCoordinationMembers_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RebootCoordinationMembers_RebootCoordinationGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "RebootCoordinationGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RebootCoordinationGroups_Name",
                table: "RebootCoordinationGroups",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RebootCoordinationMembers_DeviceId",
                table: "RebootCoordinationMembers",
                column: "DeviceId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RebootCoordinationMembers");

            migrationBuilder.DropTable(
                name: "RebootCoordinationGroups");
        }
    }
}
