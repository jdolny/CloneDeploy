using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class AddSecurityIntelligence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PackageId",
                table: "DeviceSoftware",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Publisher",
                table: "DeviceSoftware",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LinuxContext",
                table: "DeviceSoftware",
                type: "text",
                nullable: true);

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

            migrationBuilder.AddColumn<bool>(
                name: "Vulnerabilities",
                table: "UserEmailSubscription",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ThreatDigest",
                table: "UserEmailSubscription",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "UrgentThreatsSinceUtc",
                table: "UserEmailSubscription",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MajorNewsDigest",
                table: "UserEmailSubscription",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AdvisoryFeeds",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    UpdatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Data = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdvisoryFeeds", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductMappings",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    Product = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductMappings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SoftwareAssessments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SoftwareId = table.Column<int>(type: "integer", nullable: false),
                    Publisher = table.Column<string>(type: "text", nullable: false),
                    Platform = table.Column<string>(type: "text", nullable: false),
                    Product = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Findings = table.Column<string>(type: "text", nullable: false),
                    PackageId = table.Column<string>(type: "text", nullable: false, defaultValue: ""),
                    Identification = table.Column<string>(type: "text", nullable: false, defaultValue: ""),
                    IdentificationReason = table.Column<string>(type: "text", nullable: false, defaultValue: ""),
                    LinuxContext = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SoftwareAssessments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "VulnerabilityHistory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EvaluatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Devices = table.Column<int>(type: "integer", nullable: false),
                    Installations = table.Column<int>(type: "integer", nullable: false),
                    Active = table.Column<string[]>(type: "text[]", nullable: false),
                    Priority = table.Column<string[]>(type: "text[]", nullable: false),
                    NewPriority = table.Column<string[]>(type: "text[]", nullable: false),
                    Cleared = table.Column<string[]>(type: "text[]", nullable: false),
                    ConfidenceEvaluated = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VulnerabilityHistory", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "VulnerabilityExceptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    Cve = table.Column<string>(type: "text", nullable: false),
                    SoftwareKey = table.Column<string>(type: "text", nullable: false),
                    SoftwareName = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VulnerabilityExceptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VulnerabilityExceptions_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ThreatPreferences",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    Vendor = table.Column<string>(type: "text", nullable: false),
                    Product = table.Column<string>(type: "text", nullable: false),
                    ChangedBy = table.Column<string>(type: "text", nullable: false),
                    ChangedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ThreatPreferences", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SoftwareAssessments_SoftwareId_Platform",
                table: "SoftwareAssessments",
                columns: new[] { "SoftwareId", "Platform" });

            migrationBuilder.CreateIndex(
                name: "IX_VulnerabilityExceptions_DeviceId_Cve_SoftwareKey_Version",
                table: "VulnerabilityExceptions",
                columns: new[] { "DeviceId", "Cve", "SoftwareKey", "Version" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdvisoryFeeds");

            migrationBuilder.DropTable(
                name: "ProductMappings");

            migrationBuilder.DropTable(
                name: "SoftwareAssessments");

            migrationBuilder.DropTable(
                name: "VulnerabilityHistory");

            migrationBuilder.DropTable(
                name: "VulnerabilityExceptions");

            migrationBuilder.DropTable(
                name: "ThreatPreferences");

            migrationBuilder.DropColumn(
                name: "PackageId",
                table: "DeviceSoftware");

            migrationBuilder.DropColumn(
                name: "Publisher",
                table: "DeviceSoftware");

            migrationBuilder.DropColumn(
                name: "LinuxContext",
                table: "DeviceSoftware");

            migrationBuilder.DropColumn(
                name: "PatchEvidenceJson",
                table: "DeviceWindowsUpdateScan");

            migrationBuilder.DropColumn(
                name: "PatchResultsJson",
                table: "DeviceWindowsUpdateScan");

            migrationBuilder.DropColumn(
                name: "Vulnerabilities",
                table: "UserEmailSubscription");

            migrationBuilder.DropColumn(
                name: "ThreatDigest",
                table: "UserEmailSubscription");

            migrationBuilder.DropColumn(
                name: "UrgentThreatsSinceUtc",
                table: "UserEmailSubscription");

            migrationBuilder.DropColumn(
                name: "MajorNewsDigest",
                table: "UserEmailSubscription");
        }
    }
}
