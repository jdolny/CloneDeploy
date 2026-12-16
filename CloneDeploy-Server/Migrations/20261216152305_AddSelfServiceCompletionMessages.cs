using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class AddSelfServiceCompletionMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FailureMessage",
                table: "PolicyUserAccess",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuccessMessage",
                table: "PolicyUserAccess",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FailureMessage",
                table: "PolicyUserAccess");

            migrationBuilder.DropColumn(
                name: "SuccessMessage",
                table: "PolicyUserAccess");
        }
    }
}
