using System.Collections.Concurrent;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal sealed record DiscoveryReading(string Label, string? Value, string Source, string? Error = null, string? Name = null);
internal sealed record DiscoveryReport(DateTime AtUtc, List<DiscoveryReading> Readings, bool Truncated, SnmpPage? Page = null);

// Read-only diagnostics. Never claim monitoring leases or submit samples to the alert pipeline.
internal sealed class SnmpDiscovery(ICloneDeployDbFactory factory, MonitoringAdministration admin,
    ISecretProtector secrets, INetworkSource source, ILogger<SnmpDiscovery> logger)
{
    private static readonly SemaphoreSlim Slots = new(4);
    private static readonly ConcurrentDictionary<int, byte> Running = new();

    internal Task<ServiceResult<DiscoveryReport>> RunAsync(int id, Guid revision, SnmpMetric? test, CancellationToken ct, SnmpBrowse? browse = null, SnmpHardwarePlan? preview = null) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await admin.CanBindSnmpAsync()) return ServiceResult<DiscoveryReport>.Fail("SharedResource.Forbidden");
        if (preview != null && (!preview.Valid() || browse != null || test != null))
            return ServiceResult<DiscoveryReport>.Fail("Monitoring.InvalidTemplate");
        if (browse != null && (test != null || !browse.Valid())) return ServiceResult<DiscoveryReport>.Fail("Monitoring.InvalidBranch");
        if (test != null && (test.FromInventory || !test.Valid())) return ServiceResult<DiscoveryReport>.Fail("Monitoring.InvalidMetric");
        if (!Running.TryAdd(id, 0)) return ServiceResult<DiscoveryReport>.Fail("Monitoring.DiscoveryBusy");
        var entered = false;
        try
        {
            entered = Slots.Wait(0);
            if (!entered) return ServiceResult<DiscoveryReport>.Fail("Monitoring.DiscoveryBusy");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(35));
            return await CollectAsync(id, revision, test, deadline.Token, browse, preview);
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

    private async Task<ServiceResult<DiscoveryReport>> CollectAsync(int id, Guid revision, SnmpMetric? test, CancellationToken ct, SnmpBrowse? browse, SnmpHardwarePlan? preview)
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
                    Template = t.SnmpTemplate!.PlanJson, Credential = c }).SingleOrDefaultAsync(ct);
            if (row == null) return ServiceResult<DiscoveryReport>.Fail("Monitoring.Conflict");
            probe = row.ProbeId;
            if (probe.HasValue && (row.Device == null || row.Device == Guid.Empty ||
                !await DeviceGroupMembershipQuery.AllDevices(db).AnyAsync(d => d.Id == probe.Value, ct)))
                return ServiceResult<DiscoveryReport>.Fail("Monitoring.TargetProbeUnavailable");
            var access = ManagedCredentialAdministration.ReadSnmp(row.Credential, secrets);
            if (access?.Valid() != true) return ServiceResult<DiscoveryReport>.Fail("Monitoring.SnmpNotConfigured");
            plan = row.Template == null ? new() : JsonSerializer.Deserialize<SnmpHardwarePlan>(row.Template)!;
            if (preview == null) plan.HostResources = plan.Sensors = plan.Vlans = plan.Power = true;
            else plan = JsonSerializer.Deserialize<SnmpHardwarePlan>(JsonSerializer.Serialize(preview))!;
            if (!plan.Valid()) return ServiceResult<DiscoveryReport>.Fail("Monitoring.InvalidTemplate");
            request = new(Guid.NewGuid(), row.Device ?? Guid.Empty, DateTimeOffset.UtcNow.AddSeconds(19),
                row.Address, MonitorType.SnmpSystem, new NetworkSettings { Port = row.SnmpPort, TimeoutSeconds = 15 },
                access, DiscoverInterfaces: browse == null, Hardware: browse == null ? plan : null, Browse: browse);
        }

        async Task<(NetworkReply? Reply, string? Error)> Read(SnmpMetric? metric)
        {
            ct.ThrowIfCancellationRequested();
            if (metric != null && test == null)
            {
                await using var current = await factory.CreateContextAsync();
                if (!await current.Set<NetworkTarget>().AnyAsync(t => t.Id == id && t.Revision == revision, ct))
                    return (null, "Monitoring.Conflict");
            }
            var query = metric == null ? request : new NetworkRequest(Guid.NewGuid(), request.DeviceGuid,
                DateTimeOffset.UtcNow.AddSeconds(7), request.Host, MonitorType.SnmpValue,
                new NetworkSettings { Port = request.Settings!.Port, TimeoutSeconds = 3, Metric = metric }, request.Snmp);
            var reply = await source.RunAsync(probe, query, ct);
            if (reply == null || reply.Outcome == NetworkOutcome.Unavailable)
                return (null, probe.HasValue ? "Monitoring.DiscoveryProbe" : "Monitoring.CheckUnavailable");
            if (!reply.Valid(query.Id)) return (null, "Monitoring.SnmpInvalid");
            if (reply.Outcome != NetworkOutcome.Available) return (null, "Monitoring." + reply.Outcome);
            return (reply, null);
        }

        var (initial, error) = await Read(test);
        if (initial == null) return ServiceResult<DiscoveryReport>.Fail(error!);
        if (browse != null)
        {
            if (initial.Page == null) return ServiceResult<DiscoveryReport>.Fail("Monitoring.BrowserUnavailable");
            if (!initial.Page.Valid(browse)) return ServiceResult<DiscoveryReport>.Fail("Monitoring.SnmpInvalid");
            return ServiceResult<DiscoveryReport>.Ok(new(DateTime.UtcNow, [], initial.Page.Next != null, initial.Page));
        }
        var rows = new List<DiscoveryReading>();
        if (test != null)
        {
            var value = test.ConvertReading(initial.RawValue, initial.Capacity);
            rows.Add(new("MetricOid", Format(initial.RawValue), test.Oid));
            if (!string.IsNullOrEmpty(test.CapacityOid)) rows.Add(new("CapacityOid", Format(initial.Capacity), test.CapacityOid));
            rows.Add(new("DiscoveryResult", Format(value, test.Unit), $"× {test.Multiplier:G}"));
            return ServiceResult<DiscoveryReport>.Ok(new(DateTime.UtcNow, rows, false));
        }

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
        if (preview != null)
        {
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

        var candidates = await admin.TemplatesAsync();
        if (candidates.HasData)
        {
            var names = candidates.Data.Where(t => JsonSerializer.Deserialize<SnmpHardwarePlan>(t.PlanJson)!.Matches(info)).Select(t => t.Name).ToList();
            if (names.Count > 0) rows.Add(new("TemplateMatch", string.Join(", ", names), "sysObjectID / sysDescr"));
        }

        // Test a small set of Net-SNMP alternatives only for readings absent from the system poll.
        const string ucd = "1.3.6.1.4.1.2021.";
        async Task Reading(string label, double? value, string unit, string origin, SnmpMetric fallback, bool invert)
        {
            if (value.HasValue)
            {
                rows.Add(new(label, Format(value, unit), origin));
                return;
            }
            if (initial.HostFallbacks && invert)
            {
                rows.Add(new(label, null, origin + " · UCD-SNMP-MIB"));
                return;
            }
            var (response, failure) = await Read(fallback);
            var alternative = fallback.ConvertReading(response?.RawValue, response?.Capacity);
            if (invert) alternative = alternative is >= 0 and <= 100 ? 100 - alternative : null;
            else if (alternative is < -273.15 or > 1000) alternative = null;
            var ids = fallback.Oid + (fallback.CapacityOid == null ? "" : " / " + fallback.CapacityOid);
            if (alternative.HasValue) ids = invert ? $"100% − ({ids})" : $"{ids} × {fallback.Multiplier:G}";
            rows.Add(new(label, Format(alternative, unit), alternative == null ? origin + " · " + ids : ids, failure));
        }

        var cpuSource = hw?.NetCpu == true ? $"100% − {SnmpHardwarePlan.Idle}" :
            plan.CpuIdle ? $"100% − {plan.CpuOid}" : Origin(plan.CpuOid, "HOST-RESOURCES-MIB");
        await Reading("HwCpu", hw?.Cpu, "%", cpuSource, new() { Oid = SnmpHardwarePlan.Idle }, true);
        var memorySource = hw?.NetMemory == true ? $"100% − ({SnmpHardwarePlan.FreeRam} / {SnmpHardwarePlan.TotalRam})" :
            plan.Calculation switch
            {
                MemoryFormula.UsedTotal => $"{plan.MemoryOid} / {plan.FreeOid}",
                MemoryFormula.FreeTotal => $"100% − ({plan.MemoryOid} / {plan.FreeOid})",
                MemoryFormula.UsedFree => $"{plan.MemoryOid} / ({plan.MemoryOid} + {plan.FreeOid})",
                _ => Origin(plan.MemoryOid, "HOST-RESOURCES-MIB")
            };
        await Reading("HwMemory", hw?.Memory, "%", memorySource,
            new() { Oid = SnmpHardwarePlan.FreeRam, CapacityOid = SnmpHardwarePlan.TotalRam }, true);
        var sensorSource = string.IsNullOrEmpty(plan.TemperatureOid)
            ? (plan.Cisco ? "Cisco / ENTITY-SENSOR-MIB" : "ENTITY-SENSOR-MIB")
            : $"{plan.TemperatureOid} × {plan.TemperatureFactor:G}";
        await Reading("HwTemperature", hw?.Celsius, "°C", sensorSource,
            new() { Oid = ucd + "13.16.2.1.3.1", Multiplier = .001 }, false);
        var vlanPorts = ports.Where(p => p.Pvid != null).ToArray();
        var vlans = vlanPorts.Select(p => p.Pvid!.Value).Distinct().Order().ToArray();
        rows.Add(new("Vlans", vlans.Length == 0 ? null : string.Join(", ", vlans.Take(32)) + (vlans.Length > 32 ? " …" : ""),
            Origin(plan.VlanColumn, plan.Cisco ? "Cisco / Q-BRIDGE-MIB" : "Q-BRIDGE-MIB")));
        rows.Add(new("DiscoveryVlanPorts", Count(vlanPorts.Length), "ifIndex"));
        rows.Add(new("HwPower", Format(hw?.Watts, "W"), "POWER-ETHERNET-MIB"));
        rows.Add(new("HwBudget", Format(hw?.Budget, "W"), "POWER-ETHERNET-MIB"));
        if (!string.IsNullOrEmpty(plan.PortPowerColumn))
            rows.Add(new("DiscoveryPoePorts", Count(ports.Count(p => p.PoeWatts.HasValue)), plan.PortPowerColumn));
        if (plan.Cisco) rows.Add(new("DiscoveryStack", Count(snapshot?.MemberMacs?.Count ?? 0), "CISCO-STACKWISE-MIB"));
        return ServiceResult<DiscoveryReport>.Ok(new(DateTime.UtcNow, rows, snapshot?.Truncated == true || hw?.Truncated == true));
    }

    private static string Origin(string? oid, string standard) => string.IsNullOrEmpty(oid) ? standard : oid;
    private static string? Count(int count) => count > 0 ? count.ToString() : null;
    private static string? Format(double? value, string unit = "") =>
        value is double number && double.IsFinite(number) ? $"{number:G8} {unit}".TrimEnd() : null;
}
