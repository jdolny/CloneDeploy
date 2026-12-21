using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class ServiceMonitoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ServiceCredentialId",
                table: "NetworkTargets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FingerprintBaseline",
                table: "NetworkCheckStates",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PacketLoss",
                table: "NetworkCheckStates",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServiceInfoJson",
                table: "NetworkCheckStates",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_ServiceCredentialId",
                table: "NetworkTargets",
                column: "ServiceCredentialId");

            migrationBuilder.AddForeignKey(
                name: "FK_NetworkTargets_ManagedCredentials_ServiceCredentialId",
                table: "NetworkTargets",
                column: "ServiceCredentialId",
                principalTable: "ManagedCredentials",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_NetworkTargets_ManagedCredentials_ServiceCredentialId",
                table: "NetworkTargets");

            migrationBuilder.DropIndex(
                name: "IX_NetworkTargets_ServiceCredentialId",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "ServiceCredentialId",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "FingerprintBaseline",
                table: "NetworkCheckStates");

            migrationBuilder.DropColumn(
                name: "PacketLoss",
                table: "NetworkCheckStates");

            migrationBuilder.DropColumn(
                name: "ServiceInfoJson",
                table: "NetworkCheckStates");
        }
    }
}
