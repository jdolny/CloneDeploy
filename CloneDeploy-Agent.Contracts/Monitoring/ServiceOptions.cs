namespace CloneDeploy_Agent.Contracts;

public enum WebAuthentication { None, Basic, Bearer }

public sealed partial class NetworkSettings
{
    public int? MaxMilliseconds { get; set; }
    public int? MaxLossPercent { get; set; }
    public int MaxOffsetMilliseconds { get; set; } = 1000;
    public string? Banner { get; set; }
    public string? Share { get; set; }
    public string? JsonPath { get; set; }
    public string? JsonExpected { get; set; }
    public string? Headers { get; set; }
    public bool FollowRedirects { get; set; }
    public WebAuthentication Authentication { get; set; }
    public bool AlertOnReplacement { get; set; }

    public static bool ServiceOnly(MonitorType type) => type is MonitorType.Ntp or MonitorType.Smtp or
        MonitorType.Ldap or MonitorType.Smb or MonitorType.Ssh or MonitorType.Dhcp or MonitorType.Radius or MonitorType.UdpEcho;

    public bool NeedsAccess(MonitorType type) => type is MonitorType.Smb or MonitorType.Radius ||
        type == MonitorType.Http && Authentication != WebAuthentication.None;

    public bool CanUseAccess(MonitorType type) => NeedsAccess(type) || type == MonitorType.Ldap && UseTls;

    public bool ValidFor(MonitorType type) =>
        (Authentication == WebAuthentication.None || type == MonitorType.Http && UseTls) &&
        (type != MonitorType.Smb || Port == 445 && !string.IsNullOrWhiteSpace(Share) && Share.Length <= 80 &&
            Share is not ("." or "..") && Share.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) < 0 && !Share.Any(char.IsControl)) &&
        (type != MonitorType.Dhcp || Port == 67) &&
        (MaxLossPercent == null || type is MonitorType.Ping or MonitorType.Internet) &&
        (!AlertOnReplacement || type is MonitorType.CertificateExpiry or MonitorType.Ssh);

    public bool ExtendedRequest(MonitorType type) => ServiceOnly(type) || AlertOnReplacement ||
        !string.IsNullOrEmpty(Banner) || !string.IsNullOrEmpty(Headers) || !string.IsNullOrEmpty(JsonPath) ||
        FollowRedirects || Authentication != WebAuthentication.None;

    public IEnumerable<(string Name, string Value)> HeaderPairs()
    {
        if (Headers == null) yield break;
        foreach (var line in Headers.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int split = line.IndexOf(':');
            yield return split < 1 ? ("", "") : (line[..split], line[(split+1)..].Trim());
        }
    }

    private bool ValidOptions() =>
        MaxMilliseconds is null or >= 1 and <= 60000 && MaxLossPercent is null or >= 0 and <= 99 &&
        MaxOffsetMilliseconds is >= 1 and <= 86400000 && Enum.IsDefined(Authentication) &&
        (Banner == null || Banner.Length <= 256 && !Banner.Any(char.IsControl)) &&
        (string.IsNullOrEmpty(JsonPath) ? string.IsNullOrEmpty(JsonExpected) :
            JsonPath.Length <= 256 && JsonPath.Split('.').All(part => !string.IsNullOrWhiteSpace(part)) &&
            JsonExpected is { Length: <= 512 }) &&
        Headers is not { Length: > 2048 } && HeaderPairs().Count() <= 12 &&
        HeaderPairs().All(h => h.Name.Length <= 80 && h.Name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-') &&
            (h.Name.StartsWith("X-", StringComparison.OrdinalIgnoreCase) || h.Name.ToLowerInvariant() is "accept" or "accept-language" or "user-agent") &&
            h.Value.Length > 0 && h.Value.All(ch => ch is >= ' ' and <= '~'));
}

// Transient probe payload only. Never serialize this object into check settings or results.
public sealed class ServiceAccess
{
    public required string Username { get; init; }
    public required string Secret { get; init; }
}

public sealed record ServiceInfo(string? Fingerprint = null, string? Issuer = null, bool? HostnameMatches = null,
    double? OffsetMilliseconds = null, int? Stratum = null, string? ServerName = null)
{
    public bool Valid() => (Fingerprint == null || Fingerprint.Length == 64 && Fingerprint.All(char.IsAsciiHexDigit)) &&
        (Issuer == null || Issuer.Length <= 1024 && !Issuer.Any(char.IsControl)) &&
        (ServerName == null || ServerName.Length <= 256 && !ServerName.Any(char.IsControl)) &&
        (OffsetMilliseconds == null || double.IsFinite(OffsetMilliseconds.Value)) && Stratum is null or >= 1 and <= 15;
}
