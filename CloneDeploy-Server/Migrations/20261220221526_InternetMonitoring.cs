using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class InternetMonitoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "PacketLoss",
                table: "NetworkSamples",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InternetJson",
                table: "NetworkCheckStates",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PacketLoss",
                table: "NetworkSamples");

            migrationBuilder.DropColumn(
                name: "InternetJson",
                table: "NetworkCheckStates");
        }
    }
}
