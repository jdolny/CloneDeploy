using System.Text.Json;
using System.Text.Json.Serialization;

namespace CloneDeploy_Server.Backend.Services;

[JsonConverter(typeof(JsonStringEnumConverter<DashboardCard>))]
public enum DashboardCard
{
    ServerHealth, Updates, Agents, Certificates, Devices, Overdue, Approvals, Failed, Results, Checkins,
    Deployments, Scheduler, Platforms, Health, Active, Recoveries, Bandwidth, Unreachable, FailedServices,
    Cpu, Memory, Disk, SecurityAlerts, PendingChanges, SecurityHistory, ProtectionDisabled, AuthenticationFailures, ThreatIntelligence, EmergingThreats
}

public sealed record DashboardTile(DashboardCard Card, int Width, bool Visible = true);

public static class DashboardLayout
{
    private static readonly DashboardTile[] Defaults =
    [
        new(DashboardCard.ServerHealth, 12),
        new(DashboardCard.Updates, 6), new(DashboardCard.Agents, 6),
        new(DashboardCard.Devices, 3), new(DashboardCard.Overdue, 3),
        new(DashboardCard.Approvals, 3), new(DashboardCard.Failed, 3),
        new(DashboardCard.Health, 12), new(DashboardCard.Active, 6), new(DashboardCard.Recoveries, 6),
        new(DashboardCard.Certificates, 6), new(DashboardCard.Checkins, 6),
        new(DashboardCard.Results, 6), new(DashboardCard.Deployments, 6),
        new(DashboardCard.Scheduler, 6), new(DashboardCard.Platforms, 6),
        new(DashboardCard.Bandwidth, 12, false), new(DashboardCard.Unreachable, 6, false),
        new(DashboardCard.FailedServices, 6, false), new(DashboardCard.Cpu, 3, false),
        new(DashboardCard.Memory, 3, false), new(DashboardCard.Disk, 3, false),
        new(DashboardCard.SecurityAlerts, 6, false), new(DashboardCard.PendingChanges, 6, false),
        new(DashboardCard.SecurityHistory, 6, false), new(DashboardCard.ProtectionDisabled, 6, false),
        new(DashboardCard.AuthenticationFailures, 6, false), new(DashboardCard.ThreatIntelligence, 6, false),
        new(DashboardCard.EmergingThreats, 6, false)
    ];

    public static bool Security(DashboardCard card) => card is DashboardCard.SecurityAlerts or DashboardCard.PendingChanges
        or DashboardCard.SecurityHistory or DashboardCard.ProtectionDisabled or DashboardCard.AuthenticationFailures;

    public static bool Monitoring(DashboardCard card) => Security(card) || card is DashboardCard.Health or DashboardCard.Active
        or DashboardCard.Recoveries or DashboardCard.Bandwidth or DashboardCard.Unreachable
        or DashboardCard.FailedServices or DashboardCard.Cpu or DashboardCard.Memory or DashboardCard.Disk;

    public static bool Allowed(DashboardCard card, DashboardSnapshotDto user) => card switch
    {
        DashboardCard.ThreatIntelligence or DashboardCard.EmergingThreats => user.CanViewThreats,
        DashboardCard.Scheduler => user.IsAdmin,
        DashboardCard.Updates => user.CanViewUpdates,
        DashboardCard.Approvals => user.CanApprove,
        DashboardCard.Failed or DashboardCard.Results or DashboardCard.Deployments => user.CanViewTasks,
        DashboardCard.ServerHealth or DashboardCard.Agents or DashboardCard.Certificates or DashboardCard.Devices
            or DashboardCard.Overdue or DashboardCard.Checkins or DashboardCard.Platforms => user.CanViewDevices,
        _ => Monitoring(card) && user.CanMonitor
    };

    public static List<DashboardTile> Read(string? json, DashboardSnapshotDto user)
    {
        List<DashboardTile> saved = [];
        if (json != null)
        {
            try { saved = JsonSerializer.Deserialize<List<DashboardTile>>(json) ?? []; }
            catch (JsonException) { /* Use the defaults if a preference is unreadable. */ }
        }
        return saved.Concat(Defaults).Where(t => t != null && t.Width is 3 or 6 or 12 && Allowed(t.Card, user))
            .DistinctBy(t => t.Card).ToList();
    }
}
