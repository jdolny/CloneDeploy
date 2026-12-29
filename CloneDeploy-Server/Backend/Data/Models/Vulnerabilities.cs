namespace CloneDeploy_Server.Backend.Data.Models;

public sealed class VulnerabilityException
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int DeviceId { get; set; }
    public Device Device { get; set; } = null!;
    public string Cve { get; set; } = "";
    public string SoftwareKey { get; set; } = "";
    public string SoftwareName { get; set; } = "";
    public string? Version { get; set; }
    public string Reason { get; set; } = "";
    public string Notes { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime? ExpiresUtc { get; set; }
}

// Shared administrator decisions are kept separate from the replaceable public feed.
public sealed class ThreatPreference
{
    public string Id { get; set; } = "";
    public string Vendor { get; set; } = "";
    public string Product { get; set; } = "";
    public string ChangedBy { get; set; } = "";
    public DateTime ChangedUtc { get; set; }
}

public sealed class AdvisoryFeed
{
    public string Id { get; set; } = "";
    public DateTime UpdatedUtc { get; set; }
    public byte[] Data { get; set; } = [];
}

public sealed class ProductMapping
{
    public string Id { get; set; } = "";
    public string Product { get; set; } = "";
}

public sealed class SoftwareAssessment
{
    public long Id { get; set; }
    public int SoftwareId { get; set; }
    public string? LinuxContext { get; set; }
    public string PackageId { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Platform { get; set; } = "";
    public string Product { get; set; } = "";
    public string Status { get; set; } = "";
    public string Identification { get; set; } = "";
    public string IdentificationReason { get; set; } = "";
    public string Findings { get; set; } = "[]";
}

public sealed class VulnerabilityHistory
{
    public long Id { get; set; }
    public bool ConfidenceEvaluated { get; set; }
    public DateTime EvaluatedUtc { get; set; }
    public int Devices { get; set; }
    public int Installations { get; set; }
    public string[] Active { get; set; } = [];
    public string[] Priority { get; set; } = [];
    public string[] NewPriority { get; set; } = [];
    public string[] Cleared { get; set; } = [];
}
