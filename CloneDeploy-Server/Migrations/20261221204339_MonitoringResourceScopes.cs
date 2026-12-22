using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class MonitoringResourceScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int[]>(
                name: "DeviceIds",
                table: "MonitorNotificationRules",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);

            migrationBuilder.AddColumn<int[]>(
                name: "GroupIds",
                table: "MonitorNotificationRules",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);

            migrationBuilder.AddColumn<int[]>(
                name: "NetworkDeviceIds",
                table: "MonitorNotificationRules",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);

            migrationBuilder.AddColumn<int>(
                name: "Scope",
                table: "MonitorNotificationRules",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int[]>(
                name: "ServiceIds",
                table: "MonitorNotificationRules",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);

            migrationBuilder.AddColumn<int[]>(
                name: "NetworkDeviceIds",
                table: "MonitorMaintenance",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);

            migrationBuilder.AddColumn<int>(
                name: "Scope",
                table: "MonitorMaintenance",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int[]>(
                name: "ServiceIds",
                table: "MonitorMaintenance",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeviceIds",
                table: "MonitorNotificationRules");

            migrationBuilder.DropColumn(
                name: "GroupIds",
                table: "MonitorNotificationRules");

            migrationBuilder.DropColumn(
                name: "NetworkDeviceIds",
                table: "MonitorNotificationRules");

            migrationBuilder.DropColumn(
                name: "Scope",
                table: "MonitorNotificationRules");

            migrationBuilder.DropColumn(
                name: "ServiceIds",
                table: "MonitorNotificationRules");

            migrationBuilder.DropColumn(
                name: "NetworkDeviceIds",
                table: "MonitorMaintenance");

            migrationBuilder.DropColumn(
                name: "Scope",
                table: "MonitorMaintenance");

            migrationBuilder.DropColumn(
                name: "ServiceIds",
                table: "MonitorMaintenance");
        }
    }
}
