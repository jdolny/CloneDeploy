using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CloneDeploy_Agent.Contracts;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;

namespace CloneDeploy_Agent.Monitoring;

internal static partial class SnmpRunner
{
    private static readonly ObjectIdentifier[] SystemIds = Enumerable.Range(1, 6)
        .Select(i => new ObjectIdentifier($"1.3.6.1.2.1.1.{i}.0")).ToArray();

    // NetworkRunner has already resolved and checked the single configured endpoint.
    internal static async Task<NetworkReply> PollAsync(NetworkRequest request, IPEndPoint endpoint, Stopwatch watch, CancellationToken ct)
    {
        NetworkReply Reply(NetworkOutcome outcome, SnmpSystemInfo? info = null) =>
            new(request.Id, outcome, watch.Elapsed.TotalMilliseconds, SystemInfo: info);
        if (request.Snmp is not { } access || !access.Valid() || request.Settings is not { } settings)
            return Reply(NetworkOutcome.SnmpNotConfigured);
        var attempts = settings.Retries + 1;
        for (var i = 0; i < attempts; i++)
        {
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attempt.CancelAfter(TimeSpan.FromSeconds((double)settings.TimeoutSeconds / attempts));
            try
            {
                if (request.Port is { Index: <= 0 }) return Reply(NetworkOutcome.Blocked);
                if (request.Browse != null && (!request.Browse.Valid() || request.Type != MonitorType.SnmpSystem ||
                    request.Port != null || request.DiscoverInterfaces || request.Hardware != null))
                    return Reply(NetworkOutcome.Blocked);
                var metric = settings.Metric;
                if ((request.Type == MonitorType.SnmpValue) != (metric != null) ||
                    metric != null && (!metric.Valid() || request.Port != null)) return Reply(NetworkOutcome.Blocked);
                var ids = metric != null
                    ? string.IsNullOrEmpty(metric.CapacityOid) ? [new ObjectIdentifier(metric.Oid)]
                        : new ObjectIdentifier[] { new(metric.Oid), new(metric.CapacityOid) }
                    : request.Port == null ? SystemIds : PortIds(request.Port);
                var variables = ids.Select(id => new Variable(id)).ToList();
                ISnmpMessage query;
                if (access.Kind == CredentialKind.SnmpV2c)
                {
                    query = new GetRequestMessage(Messenger.NextRequestId, VersionCode.V2,
                        new OctetString(access.Secret, Encoding.UTF8), variables);
                }
                else
                {
                    var report = await Messenger.GetNextDiscovery(SnmpType.GetRequestPdu).GetResponseAsync(endpoint, attempt.Token);
                    if (report == null || report.TypeCode() != SnmpType.ReportPdu || report.Parameters.EngineId?.GetRaw().Length is not (>= 5 and <= 32))
                        return Reply(NetworkOutcome.SnmpInvalid);
                    query = new GetRequestMessage(VersionCode.V3, Messenger.NextMessageId, Messenger.NextRequestId,
                        new OctetString(access.Username, Encoding.UTF8), OctetString.Empty, variables, Provider(access), Messenger.MaxMessageSize, report);
                }
                var response = await query.GetResponseAsync(endpoint, attempt.Token);
                if (response.TypeCode() == SnmpType.ReportPdu) return Reply(NetworkOutcome.SnmpRejected);
                if (!Matches(query, response)) return Reply(NetworkOutcome.SnmpInvalid);
                if (response.Pdu().ErrorStatus.ToInt32() != 0) return Reply(NetworkOutcome.SnmpRejected);
                var fields = response.Variables();
                if (fields.Count != ids.Length || fields.Where((v, index) => !v.Id.Equals(ids[index])).Any())
                    return Reply(NetworkOutcome.SnmpInvalid);
                if (request.Browse is { } browse)
                {
                    var page = await BrowseAsync(browse, endpoint, response, query.Privacy, attempt.Token);
                    return page == null ? Reply(NetworkOutcome.SnmpInvalid) : Reply(NetworkOutcome.Available) with { Page = page };
                }
                if (metric != null)
                    return Reply(NetworkOutcome.Available) with { RawValue = Number(fields[0].Data),
                        Capacity = fields.Count == 2 ? Number(fields[1].Data) : null };
                if (request.Port is { } port)
                {
                    var reading = ReadPort(port, fields);
                    return reading?.Valid() == true ? Reply(NetworkOutcome.Available) with { Reading = reading }
                        : Reply(NetworkOutcome.SnmpInvalid);
                }
                string? Text(int index, int max = 255)
                {
                    if (fields[index].Data is not OctetString value) return null;
                    var text = new string(value.ToString(Encoding.UTF8).Where(c => !char.IsControl(c)).Take(max).ToArray()).Trim();
                    return text.Length == 0 ? null : text;
                }
                var system = new SnmpSystemInfo(Text(4), Text(0, 1024), (fields[1].Data as ObjectIdentifier)?.ToString(),
                    (fields[2].Data as TimeTicks)?.ToUInt32(), Text(3), Text(5));
                if (!system.Valid()) return Reply(NetworkOutcome.SnmpInvalid);
                var result = Reply(NetworkOutcome.Available, system);
                // Optional reads share the deadline but never determine system availability or latency.
                SnmpInterfaces? snapshot = null;
                if (request.DiscoverInterfaces)
                {
                    try { snapshot = await InterfacesAsync(endpoint, response, query.Privacy, ct); }
                    catch (Exception) { /* Some devices deny IF-MIB. */ }
                }
                if (request.Hardware?.Valid() == true && !ct.IsCancellationRequested)
                    result = result with { Hardware = await HardwareAsync(request.Hardware, snapshot, endpoint, response, query.Privacy, ct),
                        HostFallbacks = request.Hardware.HostResources };
                try { result = result with { InterfacePayload = snapshot?.Pack() }; }
                catch (Exception) { /* Retain independent hardware readings. */ }
                // Leave room for SignalR framing below the server's 64 KiB receive limit.
                if (request.DeviceGuid != Guid.Empty && result.Hardware is { Readings.Length: > 0 } hw)
                {
                    var size = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(result with { Hardware = hw with { Readings = [] } }).Length;
                    var count = 0;
                    foreach (var point in hw.Readings)
                    {
                        size += System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(point).Length + 1;
                        if (size > 60 * 1024) break;
                        count++;
                    }
                    if (count < hw.Readings.Length)
                        result = result with { Hardware = hw with { Readings = hw.Readings[..count], Truncated = true } };
                }
                return result;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (OperationCanceledException) { throw; }
            catch (SocketException) { if (i == attempts - 1) return Reply(NetworkOutcome.ConnectionFailed); }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Never pass protocol exceptions, raw PDUs or credential values into logs or replies.
                return Reply(NetworkOutcome.SnmpInvalid);
            }
        }
        return Reply(NetworkOutcome.NoResponse);
    }

    private static async Task<SnmpPage?> BrowseAsync(SnmpBrowse request, IPEndPoint endpoint,
        ISnmpMessage previous, IPrivacyProvider privacy, CancellationToken ct)
    {
        var cursor = request.After ?? request.Root;
        var user = previous.Parameters.UserName;
        var cells = new List<SnmpCell>();
        int size = 16, remaining = SnmpBrowse.Limit;
        for (int packet = 0; packet < 16 && remaining > 0; packet++)
        {
            var vars = new List<Variable> { new(new ObjectIdentifier(cursor)) };
            size = Math.Min(size, remaining);
            var query = previous.Version == VersionCode.V2
                ? new GetBulkRequestMessage(Messenger.NextRequestId, VersionCode.V2, user, 0, size, vars)
                : new GetBulkRequestMessage(VersionCode.V3, Messenger.NextMessageId, Messenger.NextRequestId,
                    user, OctetString.Empty, 0, size, vars, privacy, Messenger.MaxMessageSize, previous);
            var response = await query.GetResponseAsync(endpoint, ct);
            if (!Matches(query, response)) return null;
            var error = (ErrorCode)response.Pdu().ErrorStatus.ToInt32();
            if (error == ErrorCode.TooBig && size > 1) { size /= 2; continue; }
            var fields = response.Variables();
            if (error != ErrorCode.NoError || fields.Count == 0 || fields.Count > size) return null;
            foreach (var field in fields)
            {
                var oid = field.Id.ToString();
                if (field.Data.TypeCode == SnmpType.EndOfMibView || !oid.StartsWith(request.Root + ".", StringComparison.Ordinal))
                    return new(cells.ToArray(), null);
                if (!request.Contains(oid) || SnmpBrowse.Compare(oid, cursor) <= 0) return null;
                cursor = oid;
                remaining--;
                if (Number(field.Data) is double value) cells.Add(new(oid, value));
            }
            previous = response;
        }
        return new(cells.ToArray(), cursor);
    }

    // One read-only GET for the selected interface. No traffic or error counters for status-only rules.
    private static ObjectIdentifier[] PortIds(PortRequest port)
    {
        var columns = new List<string> { IfTable + "1", IfTable + "2", IfTable + "3", IfTable + "5",
            IfTable + "7", IfTable + "8", IfXTable + "1", IfXTable + "15", IfXTable + "19" };
        if (port.Bandwidth) columns.AddRange([IfXTable + "6", IfXTable + "10", IfTable + "10", IfTable + "16"]);
        if (port.Errors) columns.AddRange([IfTable + "14", IfTable + "20", IfTable + "13", IfTable + "19"]);
        return [SystemIds[2], .. columns.Select(c => new ObjectIdentifier($"{c}.{port.Index}"))];
    }

    private static PortReading? ReadPort(PortRequest port, IList<Variable> fields)
    {
        if (fields[0].Data is not TimeTicks uptime || (fields[1].Data as Integer32)?.ToInt32() != port.Index)
            return null;
        string? Text(int k, int length)
        {
            if (fields[k].Data is not OctetString s) return null;
            var text = new string(s.ToString(Encoding.UTF8).Where(c => !char.IsControl(c)).Take(length).ToArray()).Trim();
            return text == "" ? null : text;
        }
        var admin = (fields[5].Data as Integer32)?.ToInt32() ?? 0;
        var oper = (fields[6].Data as Integer32)?.ToInt32() ?? 0;
        var speed = (fields[4].Data as Gauge32)?.ToUInt32();
        var high = (fields[8].Data as Gauge32)?.ToUInt32();
        var hc = port.Bandwidth && fields[10].Data is Counter64 && fields[11].Data is Counter64;
        ulong? Bytes(int i) => !port.Bandwidth ? null : hc ? ((Counter64)fields[10 + i].Data).ToUInt64() :
            (fields[12 + i].Data as Counter32)?.ToUInt32();
        uint? Errors(int i) => port.Errors ? (fields[(port.Bandwidth ? 14 : 10) + i].Data as Counter32)?.ToUInt32() : null;
        return new(port.Index, Text(7, 64) ?? Text(2, 128), (fields[3].Data as Integer32)?.ToInt32() ?? 0,
            (InterfaceAdmin)admin, (InterfaceOper)oper,
            high is > 0 ? high * 1000000L : speed is > 0 and < uint.MaxValue ? speed : null,
            uptime.ToUInt32(), (fields[9].Data as TimeTicks)?.ToUInt32(), Bytes(0), Bytes(1), hc,
            Errors(0), Errors(1), Errors(2), Errors(3));
    }

    private static bool Matches(ISnmpMessage query, ISnmpMessage response) =>
        response.Version == query.Version && response.TypeCode() == SnmpType.ResponsePdu &&
        response.RequestId() == query.RequestId() && response.Parameters.UserName.Equals(query.Parameters.UserName) &&
        (query.Version != VersionCode.V3 || response.MessageId() == query.MessageId() &&
            Equals(response.Parameters.EngineId, query.Parameters.EngineId) &&
            (response.Header.SecurityLevel & (Levels.Authentication | Levels.Privacy)) ==
            (query.Header.SecurityLevel & (Levels.Authentication | Levels.Privacy)));

    private const string IfTable = "1.3.6.1.2.1.2.2.1.";
    private const string IfXTable = "1.3.6.1.2.1.31.1.1.1.";
    // ifIndex, ifDescr, ifType, ifSpeed, ifAdminStatus, ifOperStatus, ifName, ifHighSpeed, ifConnectorPresent, ifAlias
    private static readonly string[] Columns =
    [
        IfTable + "1", IfTable + "2", IfTable + "3", IfTable + "5", IfTable + "7", IfTable + "8",
        IfXTable + "1", IfXTable + "15", IfXTable + "17", IfXTable + "18"
    ];

    private static async Task<SnmpInterfaces?> InterfacesAsync(IPEndPoint endpoint, ISnmpMessage previous,
        IPrivacyProvider privacy, CancellationToken ct)
    {
        var rows = new List<SnmpInterface>();
        var repetitions = 5;
        var cursor = 0;
        for (var page = 0; page < 256; page++)
        {
            ct.ThrowIfCancellationRequested();
            var variables = Columns.Select(c => new Variable(new ObjectIdentifier($"{c}.{cursor}"))).ToList();
            var user = previous.Parameters.UserName;
            var query = previous.Version == VersionCode.V2
                ? new GetBulkRequestMessage(Messenger.NextRequestId, VersionCode.V2, user, 0, repetitions, variables)
                : new GetBulkRequestMessage(VersionCode.V3, Messenger.NextMessageId, Messenger.NextRequestId,
                    user, OctetString.Empty, 0, repetitions, variables, privacy, Messenger.MaxMessageSize, previous);
            var response = await query.GetResponseAsync(endpoint, ct);
            if (!Matches(query, response)) return null;
            var error = (ErrorCode)response.Pdu().ErrorStatus.ToInt32();
            if (error == ErrorCode.TooBig && repetitions > 1) { repetitions /= 2; continue; }
            if (error != ErrorCode.NoError) return null;
            var fields = response.Variables();
            if (fields.Count == 0 || fields.Count > Columns.Length * repetitions) return null;
            // A short response may end halfway through a row. Resume at the last complete ifIndex.
            var start = cursor;
            for (var offset = 0; offset < fields.Count; offset += Columns.Length)
            {
                var key = fields[offset];
                if (key.Data.TypeCode == SnmpType.EndOfMibView ||
                    !key.Id.ToString().StartsWith(Columns[0] + ".", StringComparison.Ordinal))
                    return rows.Count == 0 ? null : new(rows.ToArray(), false);
                if (offset + Columns.Length > fields.Count) break;
                if (key.Data is not Integer32 index || index.ToInt32() <= cursor ||
                    key.Id.ToString() != $"{Columns[0]}.{index.ToInt32()}") return null;
                if (rows.Count == SnmpInterfaces.MaxRows) return new(rows.ToArray(), true);
                cursor = index.ToInt32();

                // Sparse IF-MIB columns can advance to a different index or the next subtree.
                ISnmpData? Field(int column)
                {
                    var field = fields[offset + column];
                    return field.Id.ToString() == $"{Columns[column]}.{cursor}" ? field.Data : null;
                }
                string? Text(int column, int limit)
                {
                    if (Field(column) is not OctetString value) return null;
                    var text = new string(value.ToString(Encoding.UTF8).Where(c => !char.IsControl(c)).Take(limit).ToArray()).Trim();
                    return text.Length == 0 ? null : text;
                }
                var admin = (Field(4) as Integer32)?.ToInt32() ?? 0;
                var oper = (Field(5) as Integer32)?.ToInt32() ?? 0;
                var high = (Field(7) as Gauge32)?.ToUInt32();
                var speed = (Field(3) as Gauge32)?.ToUInt32();
                long? bps = high is > 0 ? high * 1000000L : speed is > 0 and < uint.MaxValue ? speed : null;
                rows.Add(new(cursor, Text(6, 64), Text(1, 128), Text(9, 128),
                    Math.Max(0, (Field(2) as Integer32)?.ToInt32() ?? 0),
                    admin is >= 1 and <= 3 ? (InterfaceAdmin)admin : InterfaceAdmin.Unknown,
                    oper is >= 1 and <= 7 ? (InterfaceOper)oper : InterfaceOper.Unknown, bps,
                    (Field(8) as Integer32)?.ToInt32() switch { 1 => true, 2 => false, _ => null }));
            }
            if (cursor == start) return null;
            previous = response;
        }
        return rows.Count == 0 ? null : new(rows.ToArray(), true);
    }

    internal static IPrivacyProvider Provider(SnmpAccess access)
    {
        var password = new OctetString(access.Secret, Encoding.UTF8);
        IAuthenticationProvider auth = access.Authentication switch
        {
            SnmpAuthentication.Sha256 => new SHA256AuthenticationProvider(password),
#pragma warning disable CS0618 // Explicit compatibility setting for older SNMPv3 devices.
            SnmpAuthentication.Sha1 => new SHA1AuthenticationProvider(password),
#pragma warning restore CS0618
            SnmpAuthentication.None => DefaultAuthenticationProvider.Instance,
            _ => throw new ArgumentOutOfRangeException(nameof(access))
        };
        return access.Privacy == SnmpPrivacy.Aes128
            ? new AESPrivacyProvider(new OctetString(access.PrivacySecret, Encoding.UTF8), auth)
            : new DefaultPrivacyProvider(auth);
    }
}
