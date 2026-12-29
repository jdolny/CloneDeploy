using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class MajorSecurityNewsDigest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "MajorNewsDigest",
                table: "UserEmailSubscription",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MajorNewsDigest",
                table: "UserEmailSubscription");
        }
    }
}
