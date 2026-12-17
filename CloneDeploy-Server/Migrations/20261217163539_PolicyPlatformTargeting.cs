using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class PolicyPlatformTargeting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Platforms",
                table: "PolicyActions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Platforms",
                table: "Policies",
                type: "integer",
                nullable: false,
                defaultValue: 7);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Platforms",
                table: "PolicyActions");

            migrationBuilder.DropColumn(
                name: "Platforms",
                table: "Policies");
        }
    }
}
