using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Server.Backend.Data.Models;

internal static class SnmpLibrary
{
    const string Enterprise = "1.3.6.1.4.1.";
    const string Standard = "1.3.6.1.2.1.";
    const string Pf = Enterprise + "12325.1.200.1.";
    const string Storage = Standard + "25.2.3.1.";
    const string Printer = Standard + "43.11.1.1.";

    static TemplateMetric Scalar(string key, string name, string oid, string group, string unit = "", double factor = 1)
        => new() { Key = key, Name = name, Group = group, Oid = oid, Unit = unit, Multiplier = factor, Precision = factor == 1 ? 0 : 2 };

    static TemplateMetric Disks() => new() {
        Key = "storage", Name = "Storage used", Group = "Storage", Unit = "%", Source = MetricSource.Column,
        Oid = Storage + "6", CapacityOid = Storage + "5", LabelOid = Storage + "3", Calculation = MetricCalculation.Percentage };

    static SnmpTemplate Entry(int id, string name, string category, string? enterprise, string description, SnmpHardwarePlan plan)
    {
        plan.Category = category;
        plan.MatchDescription = description;
        plan.MatchObjectId = enterprise == null ? null : Enterprise + enterprise;
        return new() { Id = id, Name = name, PlanJson = JsonSerializer.Serialize(plan) };
    }

    static SnmpTemplate Ups(int id, string name, string vendor, string enterprise) => Entry(id, name, "UPS", enterprise, vendor, new() {
        Metrics = [
            Scalar("charge", "Battery charge", Enterprise + enterprise + ".1.1.1.2.2.1.0", "Battery", "%"),
            Scalar("runtime", "Estimated runtime", Standard + "33.1.2.3.0", "Battery", "min"),
            new() { Key = "source", Name = "Output source", Group = "Power", Oid = Standard + "33.1.4.1.0",
                Labels = new() { [1] = "Other", [2] = "None", [3] = "Normal", [4] = "Bypass", [5] = "Battery", [6] = "Booster", [7] = "Reducer" } }
        ]
    });

    public static SnmpTemplate[] BuiltIns() => [
        Entry(-5, "pfSense", "Firewall", null, "pfSense", new() {
            HostResources = true, Sensors = true,
            Metrics = [
                Scalar("states", "Active states", Pf + "3.1.0", "Firewall"),
                Scalar("stateLimit", "Maximum states", Pf + "5.1.0", "Firewall"),
                new() { Key = "stateUsage", Name = "State utilization", Group = "Firewall", Unit = "%",
                    Oid = Pf + "3.1.0", CapacityOid = Pf + "5.1.0", Calculation = MetricCalculation.Percentage, Precision = 2 },
                new() { Key = "filter", Name = "Packet filter", Group = "Firewall", Oid = Pf + "1.1.0",
                    Labels = new() { [1] = "Running", [2] = "Stopped" } },
                Scalar("load1", "1 minute", Enterprise + "2021.10.1.5.1", "Load average", "", .01),
                Scalar("load5", "5 minutes", Enterprise + "2021.10.1.5.2", "Load average", "", .01),
                Scalar("load15", "15 minutes", Enterprise + "2021.10.1.5.3", "Load average", "", .01),
                Disks()
            ]
        }),
        Entry(-6, "Cisco ASA", "Firewall", null, "Adaptive Security Appliance", new() {
            CpuOid = Enterprise + "9.9.109.1.1.1.1.8.1", MemoryOid = Enterprise + "9.9.48.1.1.1.5.1", FreeOid = Enterprise + "9.9.48.1.1.1.6.1",
            Metrics = [Scalar("connections", "Active connections", Enterprise + "9.9.147.1.2.2.2.1.5.40.6", "Firewall")]
        }),
        Entry(-7, "SonicWall", "Firewall", "8741", "SonicWall", new() {
            CpuOid = Enterprise + "8741.1.3.1.3.0", HostResources = true,
            Metrics = [Scalar("connections", "Active connections", Enterprise + "8741.1.3.1.2.0", "Firewall")]
        }),
        Entry(-8, "Ubiquiti UniFi", "Network", "41112", "UniFi", new() {
            HostResources = true, Sensors = true, Vlans = true, Power = true,
            Metrics = [new() { Key = "clients", Name = "Clients", Group = "Wireless", Oid = Enterprise + "41112.1.6.1.2.1.8", Source = MetricSource.Column }]
        }),
        Ups(-9, "APC Smart-UPS", "APC", "318"),
        Ups(-10, "CyberPower", "CyberPower", "3808"),
        Entry(-11, "Generic Printer", "Printer", null, "Printer", new() {
            Metrics = [
                new() { Key = "supplies", Name = "Remaining", Group = "Supplies", Unit = "%", Source = MetricSource.Column,
                    Oid = Printer + "9", CapacityOid = Printer + "8", LabelOid = Printer + "6", Calculation = MetricCalculation.Percentage },
                new() { Key = "pages", Name = "Lifetime count", Group = "Printer", Source = MetricSource.Column, Oid = Standard + "43.10.2.1.4" }
            ]
        }),
        Entry(-12, "Synology", "Storage", "6574", "Synology", new() {
            TemperatureOid = Enterprise + "6574.1.2.0", HostResources = true, Metrics = [Disks()]
        }),
        Entry(-13, "QNAP", "Storage", "24681", "QNAP", new() {
            CpuOid = Enterprise + "24681.1.3.1.0", HostResources = true, Sensors = true, Metrics = [Disks()]
        }),
        Entry(-14, "Hardware sensors", "Universal", null, "ENTITY-SENSOR", new() {
            HostResources = true, Sensors = true,
            Metrics = [new() { Key = "temperatures", Name = "Temperature", Group = "Sensors", Unit = "°C", Source = MetricSource.Column,
                Oid = Enterprise + "2021.13.16.2.1.3", LabelOid = Enterprise + "2021.13.16.2.1.2", Multiplier = .001 }]
        })
    ];
}
