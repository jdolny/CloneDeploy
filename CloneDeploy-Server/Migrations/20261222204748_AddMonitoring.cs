using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class AddMonitoring : Migration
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

            migrationBuilder.AddColumn<string>(
                name: "DashboardLayout",
                table: "AppUserPreferences",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DetectionTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    SettingsJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DetectionTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonitorDefinitions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    SettingsJson = table.Column<string>(type: "jsonb", nullable: false),
                    WindowsScriptId = table.Column<int>(type: "integer", nullable: true),
                    MacScriptId = table.Column<int>(type: "integer", nullable: true),
                    LinuxScriptId = table.Column<int>(type: "integer", nullable: true),
                    SampleSeconds = table.Column<int>(type: "integer", nullable: false),
                    Reporting = table.Column<int>(type: "integer", nullable: false),
                    HistoryMinutes = table.Column<int>(type: "integer", nullable: false),
                    AutomaticSnmp = table.Column<bool>(type: "boolean", nullable: false),
                    AutomaticPing = table.Column<bool>(type: "boolean", nullable: false),
                    Local = table.Column<bool>(type: "boolean", nullable: false),
                    ServiceOnly = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorDefinitions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonitorDefinitions_ScriptActions_LinuxScriptId",
                        column: x => x.LinuxScriptId,
                        principalTable: "ScriptActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonitorDefinitions_ScriptActions_MacScriptId",
                        column: x => x.MacScriptId,
                        principalTable: "ScriptActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonitorDefinitions_ScriptActions_WindowsScriptId",
                        column: x => x.WindowsScriptId,
                        principalTable: "ScriptActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MonitorIncidents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    DeviceName = table.Column<string>(type: "text", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    MonitorName = table.Column<string>(type: "text", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Severity = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: true),
                    PendingRemediation = table.Column<Guid>(type: "uuid", nullable: true),
                    CheckType = table.Column<int>(type: "integer", nullable: true),
                    ValueUnit = table.Column<string>(type: "text", nullable: true),
                    StartedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ChangedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FileHash = table.Column<string>(type: "text", nullable: true),
                    BaselineAcceptedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Retired = table.Column<bool>(type: "boolean", nullable: false),
                    AcknowledgedBy = table.Column<string>(type: "text", nullable: true),
                    Muted = table.Column<bool>(type: "boolean", nullable: false),
                    InMaintenance = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorIncidents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonitorMaintenance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    StartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Minutes = table.Column<int>(type: "integer", nullable: false),
                    Repeat = table.Column<int>(type: "integer", nullable: false),
                    Scope = table.Column<int>(type: "integer", nullable: false),
                    NetworkDeviceIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    ServiceIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    ProfileIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    DeviceIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    GroupIds = table.Column<int[]>(type: "integer[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorMaintenance", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonitorNotificationRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Warning = table.Column<bool>(type: "boolean", nullable: false),
                    Critical = table.Column<bool>(type: "boolean", nullable: false),
                    Opened = table.Column<bool>(type: "boolean", nullable: false),
                    Escalated = table.Column<bool>(type: "boolean", nullable: false),
                    Recovered = table.Column<bool>(type: "boolean", nullable: false),
                    RepeatMinutes = table.Column<int>(type: "integer", nullable: false),
                    AfterEventId = table.Column<long>(type: "bigint", nullable: false),
                    DeviceIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    GroupIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    Scope = table.Column<int>(type: "integer", nullable: false),
                    NetworkDeviceIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    ServiceIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    ProfileIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    RecipientGroupIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    Addresses = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorNotificationRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NetworkProbes",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    MissingSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConfirmedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkProbes", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_NetworkProbes_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SnmpTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    PlanJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SnmpTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ActiveMonitorAlerts",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Severity = table.Column<int>(type: "integer", nullable: false),
                    ObservedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ActiveMonitorAlerts", x => new { x.DeviceId, x.MonitorId });
                    table.ForeignKey(
                        name: "FK_ActiveMonitorAlerts_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ActiveMonitorAlerts_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DeviceRemediations",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceGuid = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionGuid = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentHash = table.Column<string>(type: "text", nullable: false),
                    Automatic = table.Column<bool>(type: "boolean", nullable: false),
                    ApprovedById = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceRemediations", x => new { x.DeviceId, x.MonitorId });
                    table.ForeignKey(
                        name: "FK_DeviceRemediations_AppUsers_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "AppUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceRemediations_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceRemediations_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitorReadings",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    ObservedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReceivedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false),
                    Minimum = table.Column<double>(type: "double precision", nullable: false),
                    Average = table.Column<double>(type: "double precision", nullable: false),
                    Maximum = table.Column<double>(type: "double precision", nullable: false),
                    Previous = table.Column<int>(type: "integer", nullable: true),
                    Current = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorReadings", x => new { x.DeviceId, x.ReportId });
                    table.ForeignKey(
                        name: "FK_MonitorReadings_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MonitorReadings_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitorEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Detail = table.Column<string>(type: "text", nullable: true),
                    Actor = table.Column<string>(type: "text", nullable: true),
                    Severity = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: true),
                    Pending = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonitorEvents_MonitorIncidents_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "MonitorIncidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitoringProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Network = table.Column<bool>(type: "boolean", nullable: false),
                    DefaultDeviceType = table.Column<int>(type: "integer", nullable: true),
                    DefaultTemplateId = table.Column<int>(type: "integer", nullable: true),
                    DefaultCredentialId = table.Column<int>(type: "integer", nullable: true),
                    DefaultPort = table.Column<int>(type: "integer", nullable: true),
                    DirectCheckId = table.Column<int>(type: "integer", nullable: true),
                    Platforms = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonitoringProfiles_ManagedCredentials_DefaultCredentialId",
                        column: x => x.DefaultCredentialId,
                        principalTable: "ManagedCredentials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonitoringProfiles_MonitorDefinitions_DirectCheckId",
                        column: x => x.DirectCheckId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonitoringProfiles_SnmpTemplates_DefaultTemplateId",
                        column: x => x.DefaultTemplateId,
                        principalTable: "SnmpTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NetworkTargets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OfflineAlerts = table.Column<bool>(type: "boolean", nullable: false),
                    AvailabilityCheckId = table.Column<int>(type: "integer", nullable: false),
                    IsService = table.Column<bool>(type: "boolean", nullable: false),
                    Inherit = table.Column<int>(type: "integer", nullable: false),
                    ExcludedChecks = table.Column<int[]>(type: "integer[]", nullable: false, defaultValueSql: "ARRAY[]::integer[]"),
                    SnmpTemplateId = table.Column<int>(type: "integer", nullable: true),
                    ServiceCredentialId = table.Column<int>(type: "integer", nullable: true),
                    SnmpCredentialId = table.Column<int>(type: "integer", nullable: true),
                    SnmpPort = table.Column<int>(type: "integer", nullable: false, defaultValue: 161),
                    DeviceType = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "citext", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    ProbeId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkTargets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NetworkTargets_ManagedCredentials_ServiceCredentialId",
                        column: x => x.ServiceCredentialId,
                        principalTable: "ManagedCredentials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkTargets_ManagedCredentials_SnmpCredentialId",
                        column: x => x.SnmpCredentialId,
                        principalTable: "ManagedCredentials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkTargets_NetworkProbes_ProbeId",
                        column: x => x.ProbeId,
                        principalTable: "NetworkProbes",
                        principalColumn: "DeviceId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkTargets_SnmpTemplates_SnmpTemplateId",
                        column: x => x.SnmpTemplateId,
                        principalTable: "SnmpTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MonitorDeliveries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventId = table.Column<long>(type: "bigint", nullable: false),
                    RuleId = table.Column<int>(type: "integer", nullable: false),
                    RuleRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    DueUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reminder = table.Column<int>(type: "integer", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Sending = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitorDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonitorDeliveries_MonitorEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "MonitorEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitoringProfileDevices",
                columns: table => new
                {
                    DeviceId = table.Column<int>(type: "integer", nullable: false),
                    ProfileId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProfileDevices", x => new { x.DeviceId, x.ProfileId });
                    table.ForeignKey(
                        name: "FK_MonitoringProfileDevices_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MonitoringProfileDevices_MonitoringProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "MonitoringProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitoringProfileGroups",
                columns: table => new
                {
                    GroupId = table.Column<int>(type: "integer", nullable: false),
                    ProfileId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProfileGroups", x => new { x.GroupId, x.ProfileId });
                    table.ForeignKey(
                        name: "FK_MonitoringProfileGroups_DeviceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "DeviceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MonitoringProfileGroups_MonitoringProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "MonitoringProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MonitoringProfileMonitors",
                columns: table => new
                {
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    ProfileId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringProfileMonitors", x => new { x.MonitorId, x.ProfileId });
                    table.ForeignKey(
                        name: "FK_MonitoringProfileMonitors_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonitoringProfileMonitors_MonitoringProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "MonitoringProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NetworkCheckStates",
                columns: table => new
                {
                    TargetId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    TargetRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    NextUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Lease = table.Column<Guid>(type: "uuid", nullable: false),
                    AwaitingRecheck = table.Column<bool>(type: "boolean", nullable: false),
                    Healthy = table.Column<bool>(type: "boolean", nullable: true),
                    SinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CheckedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    HardwareJson = table.Column<string>(type: "text", nullable: true),
                    SnmpSystemJson = table.Column<string>(type: "text", nullable: true),
                    SnmpCollectedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CertificateDaysRemaining = table.Column<int>(type: "integer", nullable: true),
                    CertificateSubject = table.Column<string>(type: "text", nullable: true),
                    CertificateExpiresUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ServiceInfoJson = table.Column<string>(type: "text", nullable: true),
                    FingerprintBaseline = table.Column<string>(type: "text", nullable: true),
                    PacketLoss = table.Column<double>(type: "double precision", nullable: true),
                    DnsAnswers = table.Column<string[]>(type: "text[]", nullable: true),
                    DnsBaseline = table.Column<string[]>(type: "text[]", nullable: true),
                    InternetJson = table.Column<string>(type: "text", nullable: true),
                    Detail = table.Column<string>(type: "text", nullable: true),
                    Milliseconds = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkCheckStates", x => new { x.TargetId, x.MonitorId });
                    table.ForeignKey(
                        name: "FK_NetworkCheckStates_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NetworkCheckStates_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NetworkDependencies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ParentId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    TargetId = table.Column<int>(type: "integer", nullable: true),
                    DeviceId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkDependencies", x => x.Id);
                    table.CheckConstraint("CK_NetworkDependencies_Child", "num_nonnulls(\"TargetId\", \"DeviceId\") = 1 AND \"ParentId\" IS DISTINCT FROM \"TargetId\" ");
                    table.ForeignKey(
                        name: "FK_NetworkDependencies_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NetworkDependencies_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkDependencies_NetworkTargets_ParentId",
                        column: x => x.ParentId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkDependencies_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NetworkSamples",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TemplateMetric = table.Column<string>(type: "text", nullable: true),
                    MetricName = table.Column<string>(type: "text", nullable: true),
                    MetricUnit = table.Column<string>(type: "text", nullable: true),
                    TargetId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    TargetRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Milliseconds = table.Column<double>(type: "double precision", nullable: false),
                    PacketLoss = table.Column<double>(type: "double precision", nullable: true),
                    Reading = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkSamples", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NetworkSamples_MonitorDefinitions_MonitorId",
                        column: x => x.MonitorId,
                        principalTable: "MonitorDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NetworkSamples_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NetworkTargetProfiles",
                columns: table => new
                {
                    ProfileId = table.Column<int>(type: "integer", nullable: false),
                    TargetId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkTargetProfiles", x => new { x.ProfileId, x.TargetId });
                    table.ForeignKey(
                        name: "FK_NetworkTargetProfiles_MonitoringProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "MonitoringProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NetworkTargetProfiles_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PortWatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AwaitingRecheck = table.Column<bool>(type: "boolean", nullable: false),
                    TargetId = table.Column<int>(type: "integer", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    SnmpPort = table.Column<int>(type: "integer", nullable: false),
                    Index = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    InterfaceType = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    Lease = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    IntervalSeconds = table.Column<int>(type: "integer", nullable: false),
                    SettingsJson = table.Column<string>(type: "text", nullable: false),
                    NextUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ObservedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReadingJson = table.Column<string>(type: "text", nullable: true),
                    InBps = table.Column<double>(type: "double precision", nullable: true),
                    OutBps = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortWatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PortWatches_NetworkTargets_TargetId",
                        column: x => x.TargetId,
                        principalTable: "NetworkTargets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NetworkInterfaceSnapshots",
                columns: table => new
                {
                    TargetId = table.Column<int>(type: "integer", nullable: false),
                    MonitorId = table.Column<int>(type: "integer", nullable: false),
                    TargetRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorRevision = table.Column<Guid>(type: "uuid", nullable: false),
                    CollectedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Payload = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkInterfaceSnapshots", x => new { x.TargetId, x.MonitorId });
                    table.ForeignKey(
                        name: "FK_NetworkInterfaceSnapshots_NetworkCheckStates_TargetId_Monit~",
                        columns: x => new { x.TargetId, x.MonitorId },
                        principalTable: "NetworkCheckStates",
                        principalColumns: new[] { "TargetId", "MonitorId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PortAlertRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WatchId = table.Column<int>(type: "integer", nullable: false),
                    Condition = table.Column<int>(type: "integer", nullable: false),
                    SinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CriticalSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortAlertRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PortAlertRules_PortWatches_WatchId",
                        column: x => x.WatchId,
                        principalTable: "PortWatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PortSamples",
                columns: table => new
                {
                    WatchId = table.Column<int>(type: "integer", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    InBps = table.Column<double>(type: "double precision", nullable: false),
                    OutBps = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortSamples", x => new { x.WatchId, x.AtUtc });
                    table.ForeignKey(
                        name: "FK_PortSamples_PortWatches_WatchId",
                        column: x => x.WatchId,
                        principalTable: "PortWatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "SnmpTemplates",
                columns: new[] { "Id", "Name", "PlanJson" },
                values: new object[,]
                {
                    { -14, "Hardware sensors", "{\"Metrics\":[{\"Key\":\"temperatures\",\"Name\":\"Temperature\",\"Group\":\"Sensors\",\"Source\":1,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.2021.13.16.2.1.3\",\"CapacityOid\":null,\"LabelOid\":\"1.3.6.1.4.1.2021.13.16.2.1.2\",\"Unit\":\"\\u00B0C\",\"Multiplier\":0.001,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Universal\",\"MatchDescription\":\"ENTITY-SENSOR\",\"MatchObjectId\":null,\"Cisco\":false,\"HostResources\":true,\"Sensors\":true,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":null,\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -13, "QNAP", "{\"Metrics\":[{\"Key\":\"storage\",\"Name\":\"Storage used\",\"Group\":\"Storage\",\"Source\":1,\"Calculation\":1,\"Oid\":\"1.3.6.1.2.1.25.2.3.1.6\",\"CapacityOid\":\"1.3.6.1.2.1.25.2.3.1.5\",\"LabelOid\":\"1.3.6.1.2.1.25.2.3.1.3\",\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Storage\",\"MatchDescription\":\"QNAP\",\"MatchObjectId\":\"1.3.6.1.4.1.24681\",\"Cisco\":false,\"HostResources\":true,\"Sensors\":true,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":\"1.3.6.1.4.1.24681.1.3.1.0\",\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -12, "Synology", "{\"Metrics\":[{\"Key\":\"storage\",\"Name\":\"Storage used\",\"Group\":\"Storage\",\"Source\":1,\"Calculation\":1,\"Oid\":\"1.3.6.1.2.1.25.2.3.1.6\",\"CapacityOid\":\"1.3.6.1.2.1.25.2.3.1.5\",\"LabelOid\":\"1.3.6.1.2.1.25.2.3.1.3\",\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Storage\",\"MatchDescription\":\"Synology\",\"MatchObjectId\":\"1.3.6.1.4.1.6574\",\"Cisco\":false,\"HostResources\":true,\"Sensors\":false,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":null,\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":\"1.3.6.1.4.1.6574.1.2.0\",\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -11, "Generic Printer", "{\"Metrics\":[{\"Key\":\"supplies\",\"Name\":\"Remaining\",\"Group\":\"Supplies\",\"Source\":1,\"Calculation\":1,\"Oid\":\"1.3.6.1.2.1.43.11.1.1.9\",\"CapacityOid\":\"1.3.6.1.2.1.43.11.1.1.8\",\"LabelOid\":\"1.3.6.1.2.1.43.11.1.1.6\",\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"pages\",\"Name\":\"Lifetime count\",\"Group\":\"Printer\",\"Source\":1,\"Calculation\":0,\"Oid\":\"1.3.6.1.2.1.43.10.2.1.4\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Printer\",\"MatchDescription\":\"Printer\",\"MatchObjectId\":null,\"Cisco\":false,\"HostResources\":false,\"Sensors\":false,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":null,\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -10, "CyberPower", "{\"Metrics\":[{\"Key\":\"charge\",\"Name\":\"Battery charge\",\"Group\":\"Battery\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.3808.1.1.1.2.2.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"runtime\",\"Name\":\"Estimated runtime\",\"Group\":\"Battery\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.2.1.33.1.2.3.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"min\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"source\",\"Name\":\"Output source\",\"Group\":\"Power\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.2.1.33.1.4.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{\"1\":\"Other\",\"2\":\"None\",\"3\":\"Normal\",\"4\":\"Bypass\",\"5\":\"Battery\",\"6\":\"Booster\",\"7\":\"Reducer\"}}],\"Category\":\"UPS\",\"MatchDescription\":\"CyberPower\",\"MatchObjectId\":\"1.3.6.1.4.1.3808\",\"Cisco\":false,\"HostResources\":false,\"Sensors\":false,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":null,\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -9, "APC Smart-UPS", "{\"Metrics\":[{\"Key\":\"charge\",\"Name\":\"Battery charge\",\"Group\":\"Battery\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.318.1.1.1.2.2.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"runtime\",\"Name\":\"Estimated runtime\",\"Group\":\"Battery\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.2.1.33.1.2.3.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"min\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"source\",\"Name\":\"Output source\",\"Group\":\"Power\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.2.1.33.1.4.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{\"1\":\"Other\",\"2\":\"None\",\"3\":\"Normal\",\"4\":\"Bypass\",\"5\":\"Battery\",\"6\":\"Booster\",\"7\":\"Reducer\"}}],\"Category\":\"UPS\",\"MatchDescription\":\"APC\",\"MatchObjectId\":\"1.3.6.1.4.1.318\",\"Cisco\":false,\"HostResources\":false,\"Sensors\":false,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":null,\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -8, "Ubiquiti UniFi", "{\"Metrics\":[{\"Key\":\"clients\",\"Name\":\"Clients\",\"Group\":\"Wireless\",\"Source\":1,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.41112.1.6.1.2.1.8\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Network\",\"MatchDescription\":\"UniFi\",\"MatchObjectId\":\"1.3.6.1.4.1.41112\",\"Cisco\":false,\"HostResources\":true,\"Sensors\":true,\"Vlans\":true,\"Power\":true,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":null,\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -7, "SonicWall", "{\"Metrics\":[{\"Key\":\"connections\",\"Name\":\"Active connections\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.8741.1.3.1.2.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Firewall\",\"MatchDescription\":\"SonicWall\",\"MatchObjectId\":\"1.3.6.1.4.1.8741\",\"Cisco\":false,\"HostResources\":true,\"Sensors\":false,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":\"1.3.6.1.4.1.8741.1.3.1.3.0\",\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -6, "Cisco ASA", "{\"Metrics\":[{\"Key\":\"connections\",\"Name\":\"Active connections\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.9.9.147.1.2.2.2.1.5.40.6\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Firewall\",\"MatchDescription\":\"Adaptive Security Appliance\",\"MatchObjectId\":null,\"Cisco\":false,\"HostResources\":false,\"Sensors\":false,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":\"1.3.6.1.4.1.9.9.109.1.1.1.1.8.1\",\"MemoryOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.5.1\",\"FreeOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.6.1\",\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -5, "pfSense", "{\"Metrics\":[{\"Key\":\"states\",\"Name\":\"Active states\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.12325.1.200.1.3.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"stateLimit\",\"Name\":\"Maximum states\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.12325.1.200.1.5.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"stateUsage\",\"Name\":\"State utilization\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":1,\"Oid\":\"1.3.6.1.4.1.12325.1.200.1.3.1.0\",\"CapacityOid\":\"1.3.6.1.4.1.12325.1.200.1.5.1.0\",\"LabelOid\":null,\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":2,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"filter\",\"Name\":\"Packet filter\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.12325.1.200.1.1.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{\"1\":\"Running\",\"2\":\"Stopped\"}},{\"Key\":\"load1\",\"Name\":\"1 minute\",\"Group\":\"Load average\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.2021.10.1.5.1\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":0.01,\"Precision\":2,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"load5\",\"Name\":\"5 minutes\",\"Group\":\"Load average\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.2021.10.1.5.2\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":0.01,\"Precision\":2,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"load15\",\"Name\":\"15 minutes\",\"Group\":\"Load average\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.2021.10.1.5.3\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":0.01,\"Precision\":2,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"storage\",\"Name\":\"Storage used\",\"Group\":\"Storage\",\"Source\":1,\"Calculation\":1,\"Oid\":\"1.3.6.1.2.1.25.2.3.1.6\",\"CapacityOid\":\"1.3.6.1.2.1.25.2.3.1.5\",\"LabelOid\":\"1.3.6.1.2.1.25.2.3.1.3\",\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Firewall\",\"MatchDescription\":\"pfSense\",\"MatchObjectId\":null,\"Cisco\":false,\"HostResources\":true,\"Sensors\":true,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":null,\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" },
                    { -4, "Generic SNMP", "{\"HostResources\":true,\"Sensors\":true}" },
                    { -3, "FortiGate", "{\"Category\":\"Firewall\",\"MatchObjectId\":\"1.3.6.1.4.1.12356\",\"MatchDescription\":\"FortiGate\",\"Metrics\":[{\"Key\":\"sessions\",\"Name\":\"Active sessions\",\"Group\":\"Firewall\",\"Oid\":\"1.3.6.1.4.1.12356.101.4.1.8.0\"}],\"CpuOid\":\"1.3.6.1.4.1.12356.101.4.1.3.0\",\"MemoryOid\":\"1.3.6.1.4.1.12356.101.4.1.4.0\"}" },
                    { -2, "Cisco IOS (index 1)", "{\"Category\":\"Switch\",\"MatchDescription\":\"Cisco IOS\",\"Cisco\":true,\"CpuOid\":\"1.3.6.1.4.1.9.9.109.1.1.1.1.8.1\",\"MemoryOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.5.1\",\"FreeOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.6.1\",\"Sensors\":true,\"Vlans\":true,\"Power\":true}" },
                    { -1, "Generic Switch", "{\"Category\":\"Switch\",\"HostResources\":true,\"Sensors\":true,\"Vlans\":true,\"Power\":true}" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ActiveMonitorAlerts_MonitorId",
                table: "ActiveMonitorAlerts",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_DetectionTemplates_Type_Name",
                table: "DetectionTemplates",
                columns: new[] { "Type", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceRemediations_ApprovedById",
                table: "DeviceRemediations",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceRemediations_MonitorId",
                table: "DeviceRemediations",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_LinuxScriptId",
                table: "MonitorDefinitions",
                column: "LinuxScriptId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_MacScriptId",
                table: "MonitorDefinitions",
                column: "MacScriptId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_Name",
                table: "MonitorDefinitions",
                column: "Name",
                unique: true,
                filter: "\"Local\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDefinitions_WindowsScriptId",
                table: "MonitorDefinitions",
                column: "WindowsScriptId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDeliveries_DueUtc",
                table: "MonitorDeliveries",
                column: "DueUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorDeliveries_EventId_Address",
                table: "MonitorDeliveries",
                columns: new[] { "EventId", "Address" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorEvents_Id",
                table: "MonitorEvents",
                column: "Id",
                filter: "\"Pending\"");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorEvents_IncidentId_AtUtc",
                table: "MonitorEvents",
                columns: new[] { "IncidentId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_DeviceId_MonitorId",
                table: "MonitorIncidents",
                columns: new[] { "DeviceId", "MonitorId" },
                unique: true,
                filter: "\"ClosedUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_DeviceId_MonitorId_ChangedUtc",
                table: "MonitorIncidents",
                columns: new[] { "DeviceId", "MonitorId", "ChangedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_PendingRemediation",
                table: "MonitorIncidents",
                column: "PendingRemediation",
                filter: "\"PendingRemediation\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorIncidents_StartedUtc",
                table: "MonitorIncidents",
                column: "StartedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfileDevices_ProfileId",
                table: "MonitoringProfileDevices",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfileGroups_ProfileId",
                table: "MonitoringProfileGroups",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfileMonitors_ProfileId",
                table: "MonitoringProfileMonitors",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfiles_DefaultCredentialId",
                table: "MonitoringProfiles",
                column: "DefaultCredentialId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfiles_DefaultTemplateId",
                table: "MonitoringProfiles",
                column: "DefaultTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfiles_DirectCheckId",
                table: "MonitoringProfiles",
                column: "DirectCheckId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringProfiles_Name",
                table: "MonitoringProfiles",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorMaintenance_Name",
                table: "MonitorMaintenance",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorNotificationRules_Name",
                table: "MonitorNotificationRules",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonitorReadings_DeviceId_MonitorId_ObservedUtc",
                table: "MonitorReadings",
                columns: new[] { "DeviceId", "MonitorId", "ObservedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MonitorReadings_MonitorId",
                table: "MonitorReadings",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_MonitorReadings_ReceivedUtc",
                table: "MonitorReadings",
                column: "ReceivedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkCheckStates_MonitorId",
                table: "NetworkCheckStates",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkCheckStates_NextUtc",
                table: "NetworkCheckStates",
                column: "NextUtc");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDependencies_DeviceId_ParentId",
                table: "NetworkDependencies",
                columns: new[] { "DeviceId", "ParentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDependencies_MonitorId",
                table: "NetworkDependencies",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDependencies_ParentId",
                table: "NetworkDependencies",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDependencies_TargetId_ParentId",
                table: "NetworkDependencies",
                columns: new[] { "TargetId", "ParentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NetworkSamples_AtUtc",
                table: "NetworkSamples",
                column: "AtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkSamples_MonitorId",
                table: "NetworkSamples",
                column: "MonitorId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkSamples_TargetId_MonitorId_AtUtc",
                table: "NetworkSamples",
                columns: new[] { "TargetId", "MonitorId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargetProfiles_TargetId",
                table: "NetworkTargetProfiles",
                column: "TargetId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_Name",
                table: "NetworkTargets",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_ProbeId",
                table: "NetworkTargets",
                column: "ProbeId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_ServiceCredentialId",
                table: "NetworkTargets",
                column: "ServiceCredentialId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_SnmpCredentialId",
                table: "NetworkTargets",
                column: "SnmpCredentialId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkTargets_SnmpTemplateId",
                table: "NetworkTargets",
                column: "SnmpTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_PortAlertRules_WatchId_Condition",
                table: "PortAlertRules",
                columns: new[] { "WatchId", "Condition" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PortSamples_AtUtc",
                table: "PortSamples",
                column: "AtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PortWatches_NextUtc",
                table: "PortWatches",
                column: "NextUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PortWatches_TargetId_Address_SnmpPort_Index_Name_InterfaceT~",
                table: "PortWatches",
                columns: new[] { "TargetId", "Address", "SnmpPort", "Index", "Name", "InterfaceType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SnmpTemplates_Name",
                table: "SnmpTemplates",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A pre-monitoring server cannot interpret these credential and script types.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "ManagedCredentials" WHERE "Kind" <> 0) THEN
                        RAISE EXCEPTION 'Remove SNMP credentials before rolling back monitoring.';
                    END IF;
                    IF EXISTS (SELECT 1 FROM "ScriptActions" WHERE "IsMonitoring") THEN
                        RAISE EXCEPTION 'Remove monitoring script actions before rolling back monitoring.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "ActiveMonitorAlerts");

            migrationBuilder.DropTable(
                name: "DetectionTemplates");

            migrationBuilder.DropTable(
                name: "DeviceRemediations");

            migrationBuilder.DropTable(
                name: "MonitorDeliveries");

            migrationBuilder.DropTable(
                name: "MonitoringProfileDevices");

            migrationBuilder.DropTable(
                name: "MonitoringProfileGroups");

            migrationBuilder.DropTable(
                name: "MonitoringProfileMonitors");

            migrationBuilder.DropTable(
                name: "MonitorMaintenance");

            migrationBuilder.DropTable(
                name: "MonitorNotificationRules");

            migrationBuilder.DropTable(
                name: "MonitorReadings");

            migrationBuilder.DropTable(
                name: "NetworkDependencies");

            migrationBuilder.DropTable(
                name: "NetworkInterfaceSnapshots");

            migrationBuilder.DropTable(
                name: "NetworkSamples");

            migrationBuilder.DropTable(
                name: "NetworkTargetProfiles");

            migrationBuilder.DropTable(
                name: "PortAlertRules");

            migrationBuilder.DropTable(
                name: "PortSamples");

            migrationBuilder.DropTable(
                name: "MonitorEvents");

            migrationBuilder.DropTable(
                name: "NetworkCheckStates");

            migrationBuilder.DropTable(
                name: "MonitoringProfiles");

            migrationBuilder.DropTable(
                name: "PortWatches");

            migrationBuilder.DropTable(
                name: "MonitorIncidents");

            migrationBuilder.DropTable(
                name: "MonitorDefinitions");

            migrationBuilder.DropTable(
                name: "NetworkTargets");

            migrationBuilder.DropTable(
                name: "NetworkProbes");

            migrationBuilder.DropTable(
                name: "SnmpTemplates");

            migrationBuilder.DropColumn(
                name: "IsMonitoring",
                table: "ScriptActions");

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

            migrationBuilder.DropColumn(
                name: "DashboardLayout",
                table: "AppUserPreferences");
        }
    }
}
