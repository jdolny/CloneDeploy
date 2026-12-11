using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class AddRebootCoordinationRuntime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NeedsReview",
                table: "RebootCoordinationGroups",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RebootingDeviceId",
                table: "RebootCoordinationGroups",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RebootingDeviceName",
                table: "RebootCoordinationGroups",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecoveryStartedAtUtc",
                table: "RebootCoordinationGroups",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReservationId",
                table: "RebootCoordinationGroups",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReservedAtUtc",
                table: "RebootCoordinationGroups",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReservedBootId",
                table: "RebootCoordinationGroups",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RebootCoordinationAgentStates",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    BootId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SeenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RebootCoordinationAgentStates", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_RebootCoordinationAgentStates_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RebootCoordinationAgentStates");

            migrationBuilder.DropColumn(
                name: "NeedsReview",
                table: "RebootCoordinationGroups");

            migrationBuilder.DropColumn(
                name: "RebootingDeviceId",
                table: "RebootCoordinationGroups");

            migrationBuilder.DropColumn(
                name: "RebootingDeviceName",
                table: "RebootCoordinationGroups");

            migrationBuilder.DropColumn(
                name: "RecoveryStartedAtUtc",
                table: "RebootCoordinationGroups");

            migrationBuilder.DropColumn(
                name: "ReservationId",
                table: "RebootCoordinationGroups");

            migrationBuilder.DropColumn(
                name: "ReservedAtUtc",
                table: "RebootCoordinationGroups");

            migrationBuilder.DropColumn(
                name: "ReservedBootId",
                table: "RebootCoordinationGroups");
        }
    }
}
