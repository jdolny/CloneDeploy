using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class WindowsPatchEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PatchEvidenceJson",
                table: "DeviceWindowsUpdateScan",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PatchResultsJson",
                table: "DeviceWindowsUpdateScan",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PatchEvidenceJson",
                table: "DeviceWindowsUpdateScan");

            migrationBuilder.DropColumn(
                name: "PatchResultsJson",
                table: "DeviceWindowsUpdateScan");
        }
    }
}
