using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Server.Backend.Data.Models;

public sealed class DeviceLinuxUpdates
{
    [Key, ForeignKey(nameof(Device))]
    public int DeviceId { get; set; }
    public Device Device { get; set; } = null!;
    public DateTime? LastScanUtc { get; set; }
    public DateTime? LastInstallUtc { get; set; }
    public int? Available { get; set; }
    public int? Security { get; set; }
    public bool? RebootRequired { get; set; }
    public bool Success { get; set; }
    public string Manager { get; set; } = "";
    [Column(TypeName = "jsonb")] public string PendingJson { get; set; } = "[]";
    [Column(TypeName = "jsonb")] public string HistoryJson { get; set; } = "[]";
}

public sealed record LinuxUpdateEvent(Guid RunId, Guid ActionGuid, DateTime AtUtc, LinuxUpdateMode Mode,
    bool Success, string Detail, List<LinuxPackageUpdate> Installed);
