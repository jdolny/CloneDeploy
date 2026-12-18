using System.Net;
using System.Net.Sockets;

namespace CloneDeploy_Agent.Contracts;

public sealed class NetworkSettings : ConditionSettings
{
    public int Retries { get; set; }
    public int TimeoutSeconds { get; set; } = 5;
    public int Port { get; set; } = 443;
    public bool UseTls { get; set; } = true;
    public string Path { get; set; } = "/";
    public int ExpectedStatus { get; set; } = 200;
    public string? ExpectedContent { get; set; }
    public string? ExpectedAddress { get; set; }
    public int CertificateDays { get; set; } = 30;
    public SnmpMetric? Metric { get; set; }
    public bool TrackLatency { get; set; }

    public override string? Validate() =>
        Metric != null && !Metric.Valid() ? "Monitoring.InvalidMetric" :
        Retries is < 0 or > 2 || TimeoutSeconds is < 1 or > 30 || Port is < 1 or > 65535 || ExpectedStatus is < 200 or > 599 ||
        CertificateDays is < 1 or > 3650 || !Text(Path, 1024) || !Path.StartsWith('/') ||
        Path.StartsWith("//", StringComparison.Ordinal) || Path.Contains('\\') || Path.Contains('#') ||
        ExpectedContent is { Length: > 512 } ||
        !string.IsNullOrWhiteSpace(ExpectedAddress) && !IPAddress.TryParse(ExpectedAddress, out _)
            ? "Monitoring.InvalidNetwork" : base.Validate();

    public static bool ValidHost(string? value)
    {
        if (!Text(value, 253) || value!.Contains('%') || value.Contains('[') || value.Contains(']')) return false;
        if (IPAddress.TryParse(value, out var ip)) return Allowed(ip);
        return Uri.CheckHostName(value) == UriHostNameType.Dns &&
            value.Split('.').All(label => label.Length is > 0 and <= 63 && label[0] != '-' && label[^1] != '-' &&
                label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
    }

    public static bool Allowed(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.IPv6Any) || ip.IsIPv6LinkLocal || ip.IsIPv6Multicast) return false;
        var bytes = ip.GetAddressBytes();
        return ip.AddressFamily == AddressFamily.InterNetworkV6
            ? !bytes.Take(12).All(b => b == 0) && !ip.Equals(IPAddress.Parse("fd00:ec2::254"))
            : bytes[0] is > 0 and < 224 && !(bytes[0] == 169 && bytes[1] == 254) &&
              !ip.Equals(IPAddress.Parse("100.100.100.200")) && !ip.Equals(IPAddress.Parse("168.63.129.16"));
    }
}

public enum NetworkOutcome
{
    Available, NoResponse, ResolutionFailed, AddressMismatch, ConnectionFailed, UnexpectedStatus,
    ContentMissing, CertificateExpiring, InvalidCertificate, Blocked, Unavailable, SnmpRejected, SnmpInvalid, SnmpNotConfigured
}

public sealed record NetworkRequest(Guid Id, Guid DeviceGuid, DateTimeOffset ExpiresUtc,
    string Host, MonitorType Type, NetworkSettings? Settings, SnmpAccess? Snmp = null, bool DiscoverInterfaces = false, PortRequest? Port = null, SnmpHardwarePlan? Hardware = null, SnmpBrowse? Browse = null);

public sealed record NetworkReply(Guid Id, NetworkOutcome Outcome, double Milliseconds, int? Value = null, SnmpSystemInfo? SystemInfo = null, byte[]? InterfacePayload = null, PortReading? Reading = null, SnmpHardware? Hardware = null, double? RawValue = null, double? Capacity = null, SnmpPage? Page = null, bool HostFallbacks = false)
{
    public bool Valid(Guid expected) => expected != Guid.Empty && Id == expected && Enum.IsDefined(Outcome) &&
        Milliseconds is >= 0 and <= 60000 && (Reading == null || Reading.Valid()) && InterfacePayload is not { Length: > SnmpInterfaces.MaxPayload } && (SystemInfo == null || SystemInfo.Valid());
}
