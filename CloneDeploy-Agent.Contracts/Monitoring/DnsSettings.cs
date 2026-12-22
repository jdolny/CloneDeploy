using System.Net;
using System.Net.Sockets;

namespace CloneDeploy_Agent.Contracts;

public enum DnsRecordKind { A, AAAA, CNAME, MX, TXT, NS, SRV, PTR }
public enum DnsMatch { Exact, Contains }

public sealed class DnsSettings
{
    public DnsRecordKind RecordType { get; set; }
    public string? Server { get; set; }
    public string? Expected { get; set; }
    public DnsMatch Match { get; set; }
    public bool AlertOnChange { get; set; }

    public bool Valid()
    {
        if (!Enum.IsDefined(RecordType) || !Enum.IsDefined(Match) ||
            !string.IsNullOrWhiteSpace(Server) && (!IPAddress.TryParse(Server, out var ip) ||
                !NetworkSettings.ValidHost(Server) || !NetworkSettings.Allowed(ip))) return false;
        if (string.IsNullOrEmpty(Expected)) return true;
        if (Expected.Length > 1024 || Expected.Any(char.IsControl)) return false;
        if (Match != DnsMatch.Exact || RecordType is not (DnsRecordKind.A or DnsRecordKind.AAAA)) return true;
        return IPAddress.TryParse(Expected, out var expected) && expected.AddressFamily ==
            (RecordType == DnsRecordKind.A ? AddressFamily.InterNetwork : AddressFamily.InterNetworkV6);
    }

    public bool ValidName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (RecordType == DnsRecordKind.PTR) return IPAddress.TryParse(name, out _) && !name.Contains('%');
        if (name.EndsWith('.')) name = name[..^1];
        return name.Length is > 0 and <= 253 && !IPAddress.TryParse(name, out _) &&
            name.Split('.').All(label => label.Length is > 0 and <= 63 && label[0] != '-' && label[^1] != '-' &&
                label.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
    }

    public static bool ValidAnswers(string[] answers) => answers.Length is > 0 and <= 128 &&
        answers.All(v => v != null && !v.Any(char.IsControl)) && answers.Sum(v => (long)v.Length) <= 8192;

    public string[] Normalize(IEnumerable<string> values) =>
        values.Select(NormalizeValue).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private string NormalizeValue(string value)
    {
        if (RecordType == DnsRecordKind.TXT) return value;
        if (RecordType is DnsRecordKind.A or DnsRecordKind.AAAA && IPAddress.TryParse(value, out var address))
            return address.ToString();
        return value.Length > 1 && value.EndsWith('.') && value[^2] != ' '
            ? value[..^1].ToLowerInvariant() : value.ToLowerInvariant();
    }

    public bool Matches(string[] normalized)
    {
        if (string.IsNullOrEmpty(Expected)) return true;
        if (Match == DnsMatch.Contains)
            return normalized.Any(v => v.Contains(Expected, RecordType == DnsRecordKind.TXT ?
                StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase));
        return normalized.Contains(NormalizeValue(Expected), StringComparer.Ordinal);
    }
}
