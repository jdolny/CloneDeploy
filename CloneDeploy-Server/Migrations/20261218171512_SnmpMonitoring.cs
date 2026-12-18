using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class SnmpMonitoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SnmpCredentialId",
                table: "NetworkTargets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SnmpPort",
                table: "NetworkTargets",
                type: "integer",
                nullable: false,
                defaultValue: 161);

            migrationBuilder.AddColumn<DateTime>(
                name: "SnmpCollectedUtc",
                table: "NetworkCheckStates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SnmpSystemJson",
                table: "NetworkCheckStates",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Authentication",
                table: "ManagedCredentials",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "ManagedCredentials",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Privacy",
                table: "ManagedCredentials",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PrivacySecretEncrypted",
                table: "ManagedCredentials",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SnmpSecretEncrypted",
                table: "ManagedCredentials",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_SnmpCredentialId",
                table: "NetworkTargets",
                column: "SnmpCredentialId");

            migrationBuilder.AddForeignKey(
                name: "FK_NetworkTargets_ManagedCredentials_SnmpCredentialId",
                table: "NetworkTargets",
                column: "SnmpCredentialId",
                principalTable: "ManagedCredentials",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "ManagedCredentials" WHERE "Kind" <> 0)
                        OR EXISTS (SELECT 1 FROM "MonitorDefinitions" WHERE "Type" = 606) THEN
                        RAISE EXCEPTION 'Remove SNMP credentials and system monitors before rolling back SNMP monitoring.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_NetworkTargets_ManagedCredentials_SnmpCredentialId",
                table: "NetworkTargets");

            migrationBuilder.DropIndex(
                name: "IX_NetworkTargets_SnmpCredentialId",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "SnmpCredentialId",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "SnmpPort",
                table: "NetworkTargets");

            migrationBuilder.DropColumn(
                name: "SnmpCollectedUtc",
                table: "NetworkCheckStates");

            migrationBuilder.DropColumn(
                name: "SnmpSystemJson",
                table: "NetworkCheckStates");

            migrationBuilder.DropColumn(
                name: "Authentication",
                table: "ManagedCredentials");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ManagedCredentials");

            migrationBuilder.DropColumn(
                name: "Privacy",
                table: "ManagedCredentials");

            migrationBuilder.DropColumn(
                name: "PrivacySecretEncrypted",
                table: "ManagedCredentials");

            migrationBuilder.DropColumn(
                name: "SnmpSecretEncrypted",
                table: "ManagedCredentials");
        }
    }
}
