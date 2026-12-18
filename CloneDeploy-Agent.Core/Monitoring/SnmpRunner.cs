using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CloneDeploy_Agent.Contracts;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;

namespace CloneDeploy_Agent.Monitoring;

internal static class SnmpRunner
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
                var variables = SystemIds.Select(id => new Variable(id)).ToList();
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
                if (response.Version != query.Version || response.TypeCode() != SnmpType.ResponsePdu ||
                    response.RequestId() != query.RequestId() || !response.Parameters.UserName.Equals(query.Parameters.UserName))
                    return Reply(NetworkOutcome.SnmpInvalid);
                if (query.Version == VersionCode.V3 && (response.MessageId() != query.MessageId() ||
                    !Equals(response.Parameters.EngineId, query.Parameters.EngineId) ||
                    (response.Header.SecurityLevel & (Levels.Authentication | Levels.Privacy)) !=
                    (query.Header.SecurityLevel & (Levels.Authentication | Levels.Privacy))))
                    return Reply(NetworkOutcome.SnmpRejected);
                if (response.Pdu().ErrorStatus.ToInt32() != 0) return Reply(NetworkOutcome.SnmpRejected);
                var fields = response.Variables();
                if (fields.Count != SystemIds.Length || fields.Where((v, index) => !v.Id.Equals(SystemIds[index])).Any())
                    return Reply(NetworkOutcome.SnmpInvalid);
                string? Text(int index, int max = 255)
                {
                    if (fields[index].Data is not OctetString value) return null;
                    var text = new string(value.ToString(Encoding.UTF8).Where(c => !char.IsControl(c)).Take(max).ToArray()).Trim();
                    return text.Length == 0 ? null : text;
                }
                var system = new SnmpSystemInfo(Text(4), Text(0, 1024), (fields[1].Data as ObjectIdentifier)?.ToString(),
                    (fields[2].Data as TimeTicks)?.ToUInt32(), Text(3), Text(5));
                return system.Valid() ? Reply(NetworkOutcome.Available, system) : Reply(NetworkOutcome.SnmpInvalid);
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
