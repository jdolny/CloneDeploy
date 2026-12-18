using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class MonitoringChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsMonitoring",
                table: "ScriptActions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "BaselineAcceptedUtc",
                table: "MonitorIncidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FileHash",
                table: "MonitorIncidents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LinuxScriptId",
                table: "MonitorDefinitions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MacScriptId",
                table: "MonitorDefinitions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WindowsScriptId",
                table: "MonitorDefinitions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_LinuxScriptId",
                table: "MonitorDefinitions",
                column: "LinuxScriptId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_MacScriptId",
                table: "MonitorDefinitions",
                column: "MacScriptId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_WindowsScriptId",
                table: "MonitorDefinitions",
                column: "WindowsScriptId");

            migrationBuilder.AddForeignKey(
                name: "FK_MonitorDefinitions_ScriptActions_LinuxScriptId",
                table: "MonitorDefinitions",
                column: "LinuxScriptId",
                principalTable: "ScriptActions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MonitorDefinitions_ScriptActions_MacScriptId",
                table: "MonitorDefinitions",
                column: "MacScriptId",
                principalTable: "ScriptActions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MonitorDefinitions_ScriptActions_WindowsScriptId",
                table: "MonitorDefinitions",
                column: "WindowsScriptId",
                principalTable: "ScriptActions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "MonitorDefinitions" WHERE "Type" = 500)
                       OR EXISTS (SELECT 1 FROM "ScriptActions" WHERE "IsMonitoring") THEN
                        RAISE EXCEPTION 'Remove script monitors and Monitoring script actions before rollback.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_MonitorDefinitions_ScriptActions_LinuxScriptId",
                table: "MonitorDefinitions");

            migrationBuilder.DropForeignKey(
                name: "FK_MonitorDefinitions_ScriptActions_MacScriptId",
                table: "MonitorDefinitions");

            migrationBuilder.DropForeignKey(
                name: "FK_MonitorDefinitions_ScriptActions_WindowsScriptId",
                table: "MonitorDefinitions");

            migrationBuilder.DropIndex(
                name: "IX_MonitorDefinitions_LinuxScriptId",
                table: "MonitorDefinitions");

            migrationBuilder.DropIndex(
                name: "IX_MonitorDefinitions_MacScriptId",
                table: "MonitorDefinitions");

            migrationBuilder.DropIndex(
                name: "IX_MonitorDefinitions_WindowsScriptId",
                table: "MonitorDefinitions");

            migrationBuilder.DropColumn(
                name: "IsMonitoring",
                table: "ScriptActions");

            migrationBuilder.DropColumn(
                name: "BaselineAcceptedUtc",
                table: "MonitorIncidents");

            migrationBuilder.DropColumn(
                name: "FileHash",
                table: "MonitorIncidents");

            migrationBuilder.DropColumn(
                name: "LinuxScriptId",
                table: "MonitorDefinitions");

            migrationBuilder.DropColumn(
                name: "MacScriptId",
                table: "MonitorDefinitions");

            migrationBuilder.DropColumn(
                name: "WindowsScriptId",
                table: "MonitorDefinitions");
        }
    }
}
