using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class DnsMonitoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "DnsAnswers",
                table: "NetworkCheckStates",
                type: "text[]",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "DnsBaseline",
                table: "NetworkCheckStates",
                type: "text[]",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DnsAnswers",
                table: "NetworkCheckStates");

            migrationBuilder.DropColumn(
                name: "DnsBaseline",
                table: "NetworkCheckStates");
        }
    }
}
