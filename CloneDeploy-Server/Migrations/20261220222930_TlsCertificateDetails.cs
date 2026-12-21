using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class TlsCertificateDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CertificateDaysRemaining",
                table: "NetworkCheckStates",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CertificateExpiresUtc",
                table: "NetworkCheckStates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CertificateSubject",
                table: "NetworkCheckStates",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CertificateDaysRemaining",
                table: "NetworkCheckStates");

            migrationBuilder.DropColumn(
                name: "CertificateExpiresUtc",
                table: "NetworkCheckStates");

            migrationBuilder.DropColumn(
                name: "CertificateSubject",
                table: "NetworkCheckStates");
        }
    }
}
