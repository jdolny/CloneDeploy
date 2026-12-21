using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CloneDeploy_Server.Migrations
{
    /// <inheritdoc />
    public partial class SnmpMetricLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MetricName",
                table: "NetworkSamples",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MetricUnit",
                table: "NetworkSamples",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TemplateMetric",
                table: "NetworkSamples",
                type: "text",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -3,
                column: "PlanJson",
                value: "{\"Category\":\"Firewall\",\"MatchObjectId\":\"1.3.6.1.4.1.12356\",\"MatchDescription\":\"FortiGate\",\"Metrics\":[{\"Key\":\"sessions\",\"Name\":\"Active sessions\",\"Group\":\"Firewall\",\"Oid\":\"1.3.6.1.4.1.12356.101.4.1.8.0\"}],\"CpuOid\":\"1.3.6.1.4.1.12356.101.4.1.3.0\",\"MemoryOid\":\"1.3.6.1.4.1.12356.101.4.1.4.0\"}");

            migrationBuilder.UpdateData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -2,
                column: "PlanJson",
                value: "{\"Category\":\"Switch\",\"MatchDescription\":\"Cisco IOS\",\"Cisco\":true,\"CpuOid\":\"1.3.6.1.4.1.9.9.109.1.1.1.1.8.1\",\"MemoryOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.5.1\",\"FreeOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.6.1\",\"Sensors\":true,\"Vlans\":true,\"Power\":true}");

            migrationBuilder.UpdateData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -1,
                column: "PlanJson",
                value: "{\"Category\":\"Switch\",\"HostResources\":true,\"Sensors\":true,\"Vlans\":true,\"Power\":true}");

            var presets = new object[,]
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
                    { -5, "pfSense", "{\"Metrics\":[{\"Key\":\"states\",\"Name\":\"Active states\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.12325.1.200.1.3.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"stateLimit\",\"Name\":\"Maximum states\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.12325.1.200.1.5.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":0,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"stateUsage\",\"Name\":\"State utilization\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":1,\"Oid\":\"1.3.6.1.4.1.12325.1.200.1.3.1.0\",\"CapacityOid\":\"1.3.6.1.4.1.12325.1.200.1.5.1.0\",\"LabelOid\":null,\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":2,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"filter\",\"Name\":\"Packet filter\",\"Group\":\"Firewall\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.12325.1.200.1.1.1.0\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{\"1\":\"Running\",\"2\":\"Stopped\"}},{\"Key\":\"load1\",\"Name\":\"1 minute\",\"Group\":\"Load average\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.2021.10.1.5.1\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":0.01,\"Precision\":2,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"load5\",\"Name\":\"5 minutes\",\"Group\":\"Load average\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.2021.10.1.5.2\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":0.01,\"Precision\":2,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"load15\",\"Name\":\"15 minutes\",\"Group\":\"Load average\",\"Source\":0,\"Calculation\":0,\"Oid\":\"1.3.6.1.4.1.2021.10.1.5.3\",\"CapacityOid\":null,\"LabelOid\":null,\"Unit\":\"\",\"Multiplier\":0.01,\"Precision\":2,\"Overview\":true,\"History\":false,\"Labels\":{}},{\"Key\":\"storage\",\"Name\":\"Storage used\",\"Group\":\"Storage\",\"Source\":1,\"Calculation\":1,\"Oid\":\"1.3.6.1.2.1.25.2.3.1.6\",\"CapacityOid\":\"1.3.6.1.2.1.25.2.3.1.5\",\"LabelOid\":\"1.3.6.1.2.1.25.2.3.1.3\",\"Unit\":\"%\",\"Multiplier\":1,\"Precision\":1,\"Overview\":true,\"History\":false,\"Labels\":{}}],\"Category\":\"Firewall\",\"MatchDescription\":\"pfSense\",\"MatchObjectId\":null,\"Cisco\":false,\"HostResources\":true,\"Sensors\":true,\"Vlans\":false,\"Power\":false,\"CpuIdle\":false,\"Formula\":null,\"VlanColumn\":null,\"BridgeIndexed\":false,\"CpuOid\":null,\"MemoryOid\":null,\"FreeOid\":null,\"TemperatureOid\":null,\"TemperatureFactor\":1,\"PortPowerColumn\":null,\"PowerFactor\":1}" }
                };
            // Preserve user templates even when their names match a new built-in.
            for (var i = 0; i < presets.GetLength(0); i++)
            {
                var id = (int)presets[i, 0];
                var name = ((string)presets[i, 1]).Replace("'", "''");
                var json = ((string)presets[i, 2]).Replace("'", "''");
                migrationBuilder.Sql($"""
                    DO $template$
                    DECLARE
                        label citext := '{name}';
                        suffix integer := 0;
                    BEGIN
                        WHILE EXISTS (SELECT 1 FROM "SnmpTemplates" WHERE "Name" = label) LOOP
                            suffix := suffix + 1;
                            label := '{name} (built-in ' || suffix || ')';
                        END LOOP;
                        INSERT INTO "SnmpTemplates" ("Id", "Name", "PlanJson") VALUES ({id}, label, '{json}');
                    END $template$;
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "NetworkSamples" WHERE "TemplateMetric" IS NOT NULL;
                UPDATE "NetworkTargets" SET "SnmpTemplateId" = NULL, "Inherit" = "Inherit" & ~2
                WHERE "SnmpTemplateId" BETWEEN -14 AND -5;
                UPDATE "MonitoringProfiles" SET "DefaultTemplateId" = NULL WHERE "DefaultTemplateId" BETWEEN -14 AND -5;
                """);
            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -14);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -13);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -12);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -11);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -10);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -9);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -8);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -7);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -6);

            migrationBuilder.DeleteData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -5);

            migrationBuilder.DropColumn(
                name: "MetricName",
                table: "NetworkSamples");

            migrationBuilder.DropColumn(
                name: "MetricUnit",
                table: "NetworkSamples");

            migrationBuilder.DropColumn(
                name: "TemplateMetric",
                table: "NetworkSamples");

            migrationBuilder.UpdateData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -3,
                column: "PlanJson",
                value: "{\"CpuOid\":\"1.3.6.1.4.1.12356.101.4.1.3.0\",\"MemoryOid\":\"1.3.6.1.4.1.12356.101.4.1.4.0\"}");

            migrationBuilder.UpdateData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -2,
                column: "PlanJson",
                value: "{\"Cisco\":true,\"CpuOid\":\"1.3.6.1.4.1.9.9.109.1.1.1.1.8.1\",\"MemoryOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.5.1\",\"FreeOid\":\"1.3.6.1.4.1.9.9.48.1.1.1.6.1\",\"Sensors\":true,\"Vlans\":true,\"Power\":true}");

            migrationBuilder.UpdateData(
                table: "SnmpTemplates",
                keyColumn: "Id",
                keyValue: -1,
                column: "PlanJson",
                value: "{\"HostResources\":true,\"Sensors\":true,\"Vlans\":true,\"Power\":true}");
        }
    }
}
