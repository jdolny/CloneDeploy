using System.Text.Json;
using System.Text.Json.Serialization;

namespace CloneDeploy_Agent.Contracts;

public enum MonitorCategory { Performance, Availability, Security, Files, Logs, Custom, Network }
public enum MonitorType
{
    CpuUsage = 1, MemoryUsage = 2, DiskUsage = 3, NetworkUsage = 4, LoadAverage = 5,
    ServiceStopped = 100, ProcessMissing = 101, DeviceOffline = 102,
    GroupChanged = 200, FailedLogins = 201, FirewallDisabled = 202, FirewallChanged = 203,
    ServicesChanged = 204,
    StartupChanged = 205,
    TasksChanged = 206,
    AccountsChanged = 207,
    AuthorizedKeysChanged = 208,
    SudoersChanged = 209,
    HostsChanged = 210,
    DefenderDisabled = 211,
    SecurityEvent = 212,
    SecurityJournal = 213,
    SecurityWeb = 214,
    FileMissing = 300, FileChanged = 301,
    LogPattern = 400, WindowsEvent = 401, JournalPattern = 402, Script = 500,
    Ping = 600, TcpPort = 601, Http = 602, CertificateExpiry = 603, Dns = 604, Internet = 605, SnmpSystem = 606, SnmpValue = 607,
    Ntp = 608, Ldap = 609, Smtp = 610, Smb = 611, Ssh = 612, Dhcp = 613, Radius = 614, UdpEcho = 615
}
public enum MonitorReporting { AlertsOnly = 0, AlertsAndHistory = 1 }
public enum MonitorSeverity { Warning = 1, Critical = 2 }

public sealed record MonitorSpec(MonitorType Type, MonitorCategory Category, Func<MonitorSettings> Create,
    IReadOnlyList<string> Platforms)
{
    public bool AgentCheck => Category is MonitorCategory.Performance or MonitorCategory.Security or MonitorCategory.Logs || Type is MonitorType.ServiceStopped
        or MonitorType.ProcessMissing or MonitorType.FileMissing or MonitorType.FileChanged or MonitorType.Script;
    public bool HasBaseline => Type is MonitorType.FileChanged or MonitorType.GroupChanged or MonitorType.FirewallChanged
        or MonitorType.ServicesChanged or MonitorType.StartupChanged or MonitorType.TasksChanged or MonitorType.AccountsChanged
        or MonitorType.AuthorizedKeysChanged or MonitorType.SudoersChanged or MonitorType.HostsChanged;
    public bool SupportsHistory => Category == MonitorCategory.Performance;
}

public static class MonitorCatalog
{
    private static readonly string[] All = [AgentPlatform.Windows, AgentPlatform.MacOS, AgentPlatform.Linux];
    public static readonly IReadOnlyList<MonitorSpec> Entries =
    [
        new(MonitorType.CpuUsage, MonitorCategory.Performance, () => new UsageSettings(), All),
        new(MonitorType.MemoryUsage, MonitorCategory.Performance, () => new UsageSettings(), All),
        new(MonitorType.DiskUsage, MonitorCategory.Performance, () => new UsageSettings(), All),
        new(MonitorType.LoadAverage, MonitorCategory.Performance, () => new LoadAverageSettings(), [AgentPlatform.Linux]),
        new(MonitorType.NetworkUsage, MonitorCategory.Performance, () => new UsageSettings(), All),
        new(MonitorType.ServiceStopped, MonitorCategory.Availability, () => new NamedCheckSettings(), All),
        new(MonitorType.ProcessMissing, MonitorCategory.Availability, () => new NamedCheckSettings(), All),
        new(MonitorType.DeviceOffline, MonitorCategory.Availability, () => new ConditionSettings { DurationSeconds = 300, Severity = MonitorSeverity.Critical }, All),
        new(MonitorType.GroupChanged, MonitorCategory.Security, () => new GroupChangeSettings(), All),
        new(MonitorType.FailedLogins, MonitorCategory.Security, () => new OccurrenceSettings(), All),
        new(MonitorType.FirewallDisabled, MonitorCategory.Security, () => new ConditionSettings(), All),
        new(MonitorType.FirewallChanged, MonitorCategory.Security, () => new ConditionSettings(), All),
        new(MonitorType.ServicesChanged, MonitorCategory.Security, () => new SnapshotSettings(), [AgentPlatform.Windows, AgentPlatform.Linux]),
        new(MonitorType.StartupChanged, MonitorCategory.Security, () => new SnapshotSettings(), [AgentPlatform.Windows, AgentPlatform.Linux]),
        new(MonitorType.TasksChanged, MonitorCategory.Security, () => new SnapshotSettings(), [AgentPlatform.Windows, AgentPlatform.Linux]),
        new(MonitorType.AccountsChanged, MonitorCategory.Security, () => new SnapshotSettings(), [AgentPlatform.Windows, AgentPlatform.Linux]),
        new(MonitorType.AuthorizedKeysChanged, MonitorCategory.Security, () => new SnapshotSettings(), [AgentPlatform.Linux]),
        new(MonitorType.SudoersChanged, MonitorCategory.Security, () => new SnapshotSettings(), [AgentPlatform.Linux]),
        new(MonitorType.HostsChanged, MonitorCategory.Security, () => new SnapshotSettings(), [AgentPlatform.Windows, AgentPlatform.Linux]),
        new(MonitorType.DefenderDisabled, MonitorCategory.Security, () => new ConditionSettings(), [AgentPlatform.Windows]),
        new(MonitorType.SecurityEvent, MonitorCategory.Security, () => new SecurityEventSettings(), [AgentPlatform.Windows]),
        new(MonitorType.SecurityJournal, MonitorCategory.Security, () => new SecurityJournalSettings(), [AgentPlatform.Linux]),
        new(MonitorType.SecurityWeb, MonitorCategory.Security, () => new SecurityWebSettings(), [AgentPlatform.Windows, AgentPlatform.Linux]),
        new(MonitorType.FileMissing, MonitorCategory.Files, () => new FileCheckSettings(), All),
        new(MonitorType.FileChanged, MonitorCategory.Files, () => new FileCheckSettings(), All),
        new(MonitorType.LogPattern, MonitorCategory.Logs, () => new LogPatternSettings(), All),
        new(MonitorType.WindowsEvent, MonitorCategory.Logs, () => new EventCheckSettings(), [AgentPlatform.Windows]),
        new(MonitorType.Script, MonitorCategory.Custom, () => new ScriptCheckSettings(), All),
        new(MonitorType.JournalPattern, MonitorCategory.Logs, () => new JournalSettings(), [AgentPlatform.Linux]),
        new(MonitorType.Ping, MonitorCategory.Network, () => new NetworkSettings(), []),
        new(MonitorType.TcpPort, MonitorCategory.Network, () => new NetworkSettings(), []),
        new(MonitorType.Http, MonitorCategory.Network, () => new NetworkSettings(), []),
        new(MonitorType.CertificateExpiry, MonitorCategory.Network, () => new NetworkSettings(), []),
        new(MonitorType.Dns, MonitorCategory.Network, () => new NetworkSettings { Dns = new() }, []),
        new(MonitorType.Internet, MonitorCategory.Network, () => new NetworkSettings { Internet = new(), TimeoutSeconds = 2, TrackLatency = true }, []),
        new(MonitorType.Ntp, MonitorCategory.Network, () => new NetworkSettings { Port = 123 }, []),
        new(MonitorType.Ldap, MonitorCategory.Network, () => new NetworkSettings { Port = 636 }, []),
        new(MonitorType.Smtp, MonitorCategory.Network, () => new NetworkSettings { Port = 25, UseTls = false }, []),
        new(MonitorType.Smb, MonitorCategory.Network, () => new NetworkSettings { Port = 445 }, []),
        new(MonitorType.Ssh, MonitorCategory.Network, () => new NetworkSettings { Port = 22, AlertOnReplacement = true }, []),
        new(MonitorType.Dhcp, MonitorCategory.Network, () => new NetworkSettings { Port = 67 }, []),
        new(MonitorType.Radius, MonitorCategory.Network, () => new NetworkSettings { Port = 1812 }, []),
        new(MonitorType.UdpEcho, MonitorCategory.Network, () => new NetworkSettings { Port = 7 }, []),
        new(MonitorType.SnmpSystem, MonitorCategory.Network, () => new NetworkSettings { Port = 161, Retries = 1 }, []),
        new(MonitorType.SnmpValue, MonitorCategory.Network, () => new NetworkSettings { Port = 161, Retries = 1, Metric = new(), TrackLatency = true }, [])
    ];

    private static readonly Dictionary<MonitorType, MonitorSpec> ByType = Entries.ToDictionary(x => x.Type);
    public static MonitorSpec Get(MonitorType type) => ByType[type];

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict
    };

    public static string Encode(MonitorSettings settings) => JsonSerializer.Serialize(settings, settings.GetType(), Options);

    public static MonitorSettings Decode(MonitorType type, string json) =>
        JsonSerializer.Deserialize(json, Get(type).Create().GetType(), Options) as MonitorSettings
            ?? throw new JsonException("Missing monitor settings.");
}

public sealed record AgentMonitor(int Id, Guid Revision, MonitorType Type, int SampleSeconds,
    int ReportSeconds, JsonElement Settings, MonitorSeverity? Active = null)
{
    [JsonIgnore] public MonitorScript? Script { get; init; }
    public string? AcceptedHash { get; init; }
    public MonitorSettings ReadSettings() => MonitorCatalog.Decode(Type, Settings.GetRawText());
}

// Null current severity indicates recovery.
public sealed record MonitorTransition(MonitorSeverity? Previous, MonitorSeverity? Current);

public sealed record MonitoringConfiguration(IReadOnlyList<AgentMonitor> Monitors);
