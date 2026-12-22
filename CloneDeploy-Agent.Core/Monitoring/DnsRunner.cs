using System.Diagnostics;
using System.Net;
using CloneDeploy_Agent.Contracts;
using DnsClient;
using DnsClient.Protocol;

namespace CloneDeploy_Agent.Monitoring;

internal static class DnsRunner
{
    internal static async Task<NetworkReply> QueryAsync(NetworkRequest request, DnsSettings dns,
        Stopwatch watch, CancellationToken ct)
    {
        var servers = string.IsNullOrWhiteSpace(dns.Server)
            ? NameServer.ResolveNameServers(skipIPv6SiteLocal: true, fallbackToGooglePublicDns: false).ToArray()
            : [new NameServer(IPAddress.Parse(dns.Server))];
        return await QueryServersAsync(request, dns, servers, watch, ct);
    }

    internal static async Task<NetworkReply> QueryServersAsync(NetworkRequest request, DnsSettings dns,
        NameServer[] servers, Stopwatch watch, CancellationToken ct)
    {
        NetworkReply Reply(NetworkOutcome outcome) => new(request.Id, outcome, watch.Elapsed.TotalMilliseconds);
        if (servers.Length == 0) return Reply(NetworkOutcome.Unavailable);
        try
        {
            var client = new LookupClient(new LookupClientOptions(servers)
            {
                UseCache = false, Retries = 0, Timeout = TimeSpan.FromSeconds(request.Settings!.TimeoutSeconds),
                UseRandomNameServer = false, UseTcpFallback = true, ThrowDnsErrors = false
            });
            var response = dns.RecordType == DnsRecordKind.PTR
                ? await client.QueryReverseAsync(IPAddress.Parse(request.Host), ct)
                : await client.QueryAsync(request.Host, Enum.Parse<QueryType>(dns.RecordType.ToString()), QueryClass.IN, ct);
            if (response.HasError) return Reply(NetworkOutcome.ResolutionFailed);
            var answers = dns.Normalize(response.Answers.Select(r => Format(dns.RecordType, r)).OfType<string>());
            if (answers.Length == 0) return Reply(NetworkOutcome.ResolutionFailed);
            if (!DnsSettings.ValidAnswers(answers)) return Reply(NetworkOutcome.Unavailable);
            return Reply(NetworkOutcome.Available) with { DnsAnswers = answers };
        }
        catch (DnsResponseException) { return Reply(NetworkOutcome.ResolutionFailed); }
        catch (ArgumentException) { return Reply(NetworkOutcome.ResolutionFailed); }
    }

    internal static string? Format(DnsRecordKind type, DnsResourceRecord record) => (type, record) switch
    {
        (DnsRecordKind.A, ARecord r) => r.Address.ToString(),
        (DnsRecordKind.AAAA, AaaaRecord r) => r.Address.ToString(),
        (DnsRecordKind.CNAME, CNameRecord r) => r.CanonicalName.Value,
        (DnsRecordKind.NS, NsRecord r) => r.NSDName.Value,
        (DnsRecordKind.PTR, PtrRecord r) => r.PtrDomainName.Value,
        (DnsRecordKind.MX, MxRecord r) => $"{r.Preference} {r.Exchange.Value}",
        (DnsRecordKind.SRV, SrvRecord r) => $"{r.Priority} {r.Weight} {r.Port} {r.Target.Value}",
        (DnsRecordKind.TXT, TxtRecord r) => string.Concat(r.Text),
        _ => null
    };
}
