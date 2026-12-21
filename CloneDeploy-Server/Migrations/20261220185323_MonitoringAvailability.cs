using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class MonitoringAvailability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AwaitingRecheck",
                table: "PortWatches",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "AvailabilityCheckId",
                table: "NetworkTargets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AwaitingRecheck",
                table: "NetworkCheckStates",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AwaitingRecheck",
                table: "PortWatches");

            migrationBuilder.DropColumn(
                name: "AvailabilityCheckId",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "AwaitingRecheck",
                table: "NetworkCheckStates");
        }
    }
}
