using System.Collections.Concurrent;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal sealed record DiscoveryReading(string Label, string? Value, string Source, string? Error = null, string? Name = null);
internal sealed record DiscoveryReport(DateTime AtUtc, List<DiscoveryReading> Readings, bool Truncated);

// Read-only diagnostics. Never claim monitoring leases or submit samples to the alert pipeline.
internal sealed class SnmpDiscovery(ICloneDeployDbFactory factory, MonitoringAdministration admin,
    ISecretProtector secrets, INetworkSource source, ILogger<SnmpDiscovery> logger)
{
    private static readonly SemaphoreSlim Slots = new(4);
    private static readonly ConcurrentDictionary<int, byte> Running = new();

    internal Task<ServiceResult<DiscoveryReport>> RunAsync(int id, Guid revision, SnmpHardwarePlan preview, CancellationToken ct) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await admin.CanBindSnmpAsync()) return ServiceResult<DiscoveryReport>.Fail("SharedResource.Forbidden");
        if (!preview.Valid()) return ServiceResult<DiscoveryReport>.Fail("Monitoring.InvalidTemplate");
        if (!Running.TryAdd(id, 0)) return ServiceResult<DiscoveryReport>.Fail("Monitoring.DiscoveryBusy");
        var entered = false;
        try
        {
            entered = Slots.Wait(0);
            if (!entered) return ServiceResult<DiscoveryReport>.Fail("Monitoring.DiscoveryBusy");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(35));
            return await CollectAsync(id, revision, preview, deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ServiceResult<DiscoveryReport>.Fail("Monitoring.NoResponse");
        }
        finally
        {
            if (entered) Slots.Release();
            Running.TryRemove(id, out _);
        }
    }, logger);

    private async Task<ServiceResult<DiscoveryReport>> CollectAsync(int id, Guid revision, SnmpHardwarePlan preview, CancellationToken ct)
    {
        // Only the saved target can determine the credential, destination and probe.
        NetworkRequest request;
        int? probe;
        SnmpHardwarePlan plan;
        await using (var db = await factory.CreateContextAsync())
        {
            var row = await (from t in db.Set<NetworkTarget>().AsNoTracking()
                join c in db.ManagedCredentials.IgnoreQueryFilters() on t.SnmpCredentialId equals c.Id
                where t.Id == id && t.Revision == revision && c.Kind != CredentialKind.Password
                select new { t.Address, t.SnmpPort, t.ProbeId, Device = (Guid?)t.Probe!.Device.Guid,
                    Credential = c }).SingleOrDefaultAsync(ct);
            if (row == null) return ServiceResult<DiscoveryReport>.Fail("Monitoring.Conflict");
            probe = row.ProbeId;
            if (probe.HasValue && (row.Device == null || row.Device == Guid.Empty ||
                !await DeviceGroupMembershipQuery.AllDevices(db).AnyAsync(d => d.Id == probe.Value, ct)))
                return ServiceResult<DiscoveryReport>.Fail("Monitoring.TargetProbeUnavailable");
            var access = ManagedCredentialAdministration.ReadSnmp(row.Credential, secrets);
            if (access?.Valid() != true) return ServiceResult<DiscoveryReport>.Fail("Monitoring.SnmpNotConfigured");
            plan = JsonSerializer.Deserialize<SnmpHardwarePlan>(JsonSerializer.Serialize(preview))!;
            if (!plan.Valid()) return ServiceResult<DiscoveryReport>.Fail("Monitoring.InvalidTemplate");
            request = new(Guid.NewGuid(), row.Device ?? Guid.Empty, DateTimeOffset.UtcNow.AddSeconds(19),
                row.Address, MonitorType.SnmpSystem, new NetworkSettings { Port = row.SnmpPort, TimeoutSeconds = 15 },
                access, DiscoverInterfaces: true, Hardware: plan);
        }

        ct.ThrowIfCancellationRequested();
        var initial = await source.RunAsync(probe, request, ct);
        if (initial == null || initial.Outcome == NetworkOutcome.Unavailable)
            return ServiceResult<DiscoveryReport>.Fail(probe.HasValue ? "Monitoring.DiscoveryProbe" : "Monitoring.CheckUnavailable");
        if (!initial.Valid(request.Id)) return ServiceResult<DiscoveryReport>.Fail("Monitoring.SnmpInvalid");
        if (initial.Outcome != NetworkOutcome.Available) return ServiceResult<DiscoveryReport>.Fail("Monitoring." + initial.Outcome);
        var rows = new List<DiscoveryReading>();
        if (initial.SystemInfo is not { } info || !info.Valid()) return ServiceResult<DiscoveryReport>.Fail("Monitoring.SnmpInvalid");
        var snapshot = SnmpInterfaces.Unpack(initial.InterfacePayload);
        var ports = snapshot?.Rows ?? [];
        var hw = initial.Hardware?.ForPlan(plan);
        rows.Add(new("SnmpName", info.Name, "SNMPv2-MIB"));
        rows.Add(new("SnmpDescription", info.Description, "SNMPv2-MIB"));
        rows.Add(new("SnmpObjectId", info.ObjectId, "SNMPv2-MIB"));
        rows.Add(new("Interfaces", Count(ports.Length), "IF-MIB"));

        foreach (var metric in plan.Metrics)
        {
            var samples = hw?.Readings.Where(r => r.Key == metric.Key).ToList() ?? [];
            var origin = string.IsNullOrEmpty(metric.Oid) ? metric.Source.ToString() : metric.Oid;
            if (samples.Count == 0) rows.Add(new("", null, origin, Name: metric.Name));
            foreach (var sample in samples)
            {
                var oid = sample.Index == null ? origin : $"{origin}.{sample.Index}";
                rows.Add(new("", sample.Value != null ? metric.Format(sample.Value) : null, oid,
                    metric.Calculation == MetricCalculation.Rate ? "Monitoring.TemplateRate" : null, sample.Title(metric)));
            }
        }
        rows.Add(new("HwCpu", Format(hw?.Cpu, "%"), Origin(plan.CpuOid, "CPU")));
        rows.Add(new("HwMemory", Format(hw?.Memory, "%"), Origin(plan.MemoryOid, "RAM")));
        rows.Add(new("HwTemperature", Format(hw?.Celsius, "°C"), Origin(plan.TemperatureOid, "Sensors")));
        if (plan.Power)
        {
            rows.Add(new("HwPower", Format(hw?.Watts, "W"), "POWER-ETHERNET-MIB"));
            rows.Add(new("HwBudget", Format(hw?.Budget, "W"), "POWER-ETHERNET-MIB"));
        }
        if (plan.Vlans || plan.VlanColumn != null) rows.Add(new("DiscoveryVlanPorts", Count(ports.Count(p => p.Pvid != null)), "ifIndex"));
        return ServiceResult<DiscoveryReport>.Ok(new(DateTime.UtcNow, rows, snapshot?.Truncated == true || hw?.Truncated == true));
    }

    private static string Origin(string? oid, string standard) => string.IsNullOrEmpty(oid) ? standard : oid;
    private static string? Count(int count) => count > 0 ? count.ToString() : null;
    private static string? Format(double? value, string unit = "") =>
        value is double number && double.IsFinite(number) ? $"{number:G8} {unit}".TrimEnd() : null;
}
