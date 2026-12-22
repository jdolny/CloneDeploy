using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

internal sealed class SecurityChecks(string directory)
{
    internal async Task<CheckResult> ReadAsync(Guid device, AgentMonitor rule, ConditionSettings settings, CancellationToken ct)
    {
        switch (rule.Type)
        {
            case MonitorType.DefenderDisabled:
                return await SecurityInventory.DefenderAsync(settings, ct);
            case var _ when settings is SnapshotSettings snapshot:
                var inventory = await SecurityInventory.CollectAsync(rule.Type, ct);
                return await CompareAsync(device, rule, snapshot, inventory, ct);
            case MonitorType.GroupChanged:
                var group = (GroupChangeSettings)settings;
                var members = OperatingSystem.IsWindows() ? WindowsSecurity.Group(group.Group) :
                    await UnixSecurity.GroupAsync(group.Group, ct);
                return await CompareAsync(device, rule, group, members, ct);
            case MonitorType.FailedLogins:
                var attempts = (OccurrenceSettings)settings;
                var count = OperatingSystem.IsWindows() ? WindowsSecurity.Failures(attempts, ct) :
                    await UnixSecurity.FailuresAsync(attempts, ct);
                return FailureResult(attempts, count);
            case MonitorType.FirewallDisabled:
                var disabled = OperatingSystem.IsWindows() ? WindowsSecurity.Disabled() :
                    await UnixSecurity.DisabledAsync(ct);
                return new(disabled == null ? null : settings.Severity, disabled ?? "Firewall enabled");
            case MonitorType.FirewallChanged:
                var rules = OperatingSystem.IsWindows() ? WindowsSecurity.Rules(ct) : await UnixSecurity.RulesAsync(ct);
                return await CompareAsync(device, rule, settings, rules, ct);
            default: throw new InvalidDataException();
        }
    }

    internal static CheckResult FailureResult(OccurrenceSettings settings, int count) =>
        count >= settings.Count
            ? new(settings.Severity, $"At least {settings.Count} failed logins in {settings.WindowMinutes} minutes")
            : new(null, $"Failed logins below {settings.Count} in {settings.WindowMinutes} minutes");

    // Persist direct members locally. Firewall snapshots and agent reports contain no rule bodies.
    private sealed record Snapshot(string Hash, string[] Members);
    private sealed record Baselines(Snapshot Approved, Snapshot[] Pending);
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal async Task<CheckResult> CompareAsync(Guid device, AgentMonitor rule, ConditionSettings settings,
        IEnumerable<string> entries, CancellationToken ct)
    {
        var group = settings as GroupChangeSettings;
        var snapshot = settings as SnapshotSettings;
        var exclude = snapshot?.Exclusion();
        var key = Hash($"{rule.Type}/{group?.Group}" + (snapshot == null ? "" : "/" + snapshot.Exclude));
        var root = Path.Combine(directory, "monitor-baselines");
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(root);
        else Directory.CreateDirectory(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var path = Path.Combine(root, $"{device:N}-{rule.Id}-{key}.json");
        var lines = entries.Where(e => exclude?.IsMatch(e.Split('\t')[0]) != true).Order(StringComparer.Ordinal).ToArray();
        var current = new Snapshot(Hash(JsonSerializer.Serialize(lines)), group == null && snapshot == null ? [] : lines);
        var previous = File.Exists(path)
            ? JsonSerializer.Deserialize<Baselines>(await File.ReadAllTextAsync(path, ct)) ?? throw new InvalidDataException()
            : null;
        var baseline = previous?.Approved;
        var pending = previous?.Pending ?? [];
        // Check-ins may lag several samples. Never treat a different snapshot as approved.
        if (rule.AcceptedHash is { } accepted && accepted != baseline?.Hash)
        {
            baseline = current.Hash == accepted ? current : pending.FirstOrDefault(s => s.Hash == accepted);
            if (baseline == null)
            {
                if (snapshot != null) return new(settings.Severity, "Snapshot differs from approved state", current.Hash);
                if (group != null)
                    return new(settings.Severity, $"{group.Group} differs from the approved membership", current.Hash);
                baseline = new(accepted, []);
            }
        }
        if (baseline == null && (rule.Active != null || rule.AcceptedHash != null))
            throw new InvalidDataException("Missing security baseline.");
        baseline ??= current;
        var changed = current.Hash != baseline.Hash;
        var detail = changed ? "Firewall rules changed" : "Matches baseline";
        if (group != null && changed)
        {
            var added = group.Added ? current.Members.Except(baseline.Members).ToArray() : [];
            var removed = group.Removed ? baseline.Members.Except(current.Members).ToArray() : [];
            changed = added.Length + removed.Length > 0;
            detail = changed ? $"{group.Group} {Describe("added", added)} {Describe("removed", removed)}".Trim()
                : "No monitored membership changes";
        }
        if (snapshot != null && changed)
        {
            var before = baseline.Members.Select(s => s.Split('\t')).ToDictionary(s => s[0]);
            var after = lines.Select(s => s.Split('\t')).ToDictionary(s => s[0]);
            var differences = new List<string>();
            if (snapshot.Added)
                foreach (var name in after.Keys.Except(before.Keys)) differences.Add($"Added {name} {after[name][2]}".Trim());
            if (snapshot.Removed)
                foreach (var name in before.Keys.Except(after.Keys)) differences.Add($"Removed {name} {before[name][2]}".Trim());
            if (snapshot.Modified)
                foreach (var name in before.Keys.Intersect(after.Keys))
                    if (before[name][1] != after[name][1])
                    {
                        var old = before[name][2];
                        var value = after[name][2];
                        differences.Add(old == value ? $"Modified {name} (content changed)" : $"Modified {name}: {old} -> {value}");
                    }
            changed = differences.Count > 0;
            detail = changed ? $"{differences.Count} changes: " + string.Join("; ", differences.Take(12)) : "No monitored changes";
        }
        // Keep bounded local history for directional comparisons after an approval.
        if (previous?.Approved.Hash != baseline.Hash || changed && pending.FirstOrDefault()?.Hash != current.Hash)
        {
            if (changed) pending = pending.Prepend(current).DistinctBy(s => s.Hash).Take(4).ToArray();
            var temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(new Baselines(baseline, pending)), ct);
                File.Move(temp, path, true);
            }
            finally { File.Delete(temp); }
        }
        return changed ? new(settings.Severity, detail, current.Hash) : new(null, detail);
    }

    private static string Describe(string action, string[] names) =>
        names.Length == 0 ? "" : $"{action} ({names.Length}) {string.Join(", ", names.Take(10))}";
}
