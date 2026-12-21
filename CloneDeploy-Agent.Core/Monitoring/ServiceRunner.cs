using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using Renci.SshNet;
using Renci.SshNet.Common;
using SMBLibrary;
using SMBLibrary.Client;

namespace CloneDeploy_Agent.Monitoring;

internal static class ServiceRunner
{
    internal static async Task<HttpResponseMessage?> GetAsync(HttpClient client, Uri endpoint, bool follow, CancellationToken ct)
    {
        for (var hop = 0; ; hop++)
        {
            var response = await client.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!follow || (int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            using (response)
            {
                if (hop >= 5 || response.Headers.Location is not { } location ||
                    !Uri.TryCreate(endpoint, location, out var next) || next.UserInfo.Length > 0 ||
                    next.Scheme != endpoint.Scheme || next.Authority != endpoint.Authority) return null;
                endpoint = next;
            }
        }
    }

    internal static bool Matches(ReadOnlyMemory<byte> body, NetworkSettings settings)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var value = json.RootElement;
            foreach (var part in settings.JsonPath!.Split('.'))
            {
                if (value.ValueKind == JsonValueKind.Array && int.TryParse(part, out var index) &&
                    index >= 0 && index < value.GetArrayLength()) value = value[index];
                else if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(part, out value)) return false;
            }
            return (value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText()) == settings.JsonExpected;
        }
        catch (JsonException) { return false; }
    }

    internal static async Task<bool> ContainsAsync(Stream stream, string expected, CancellationToken ct)
    {
        var buffer = new byte[4096];
        var bytes = Encoding.UTF8.GetBytes(expected);
        int used = 0;
        while (used < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(used), ct);
            if (count == 0) break;
            used += count;
            if (buffer.AsSpan(0, used).IndexOf(bytes) >= 0) return true;
        }
        return false;
    }

    internal static async Task<NetworkReply> RunAsync(NetworkRequest request, IPAddress ip, Stopwatch watch, CancellationToken ct)
    {
        var settings = request.Settings!;
        NetworkReply Result(NetworkOutcome outcome, ServiceInfo? info = null) =>
            new(request.Id, outcome, watch.Elapsed.TotalMilliseconds, Info: info);
        if (request.Type is MonitorType.Ntp or MonitorType.Dhcp or MonitorType.Radius or MonitorType.UdpEcho)
            return await DatagramChecks.RunAsync(request, ip, watch, ct);
        if (request.Type == MonitorType.Ssh)
        {
            // Stop at key exchange, before user authentication.
            var connection = new Renci.SshNet.ConnectionInfo(ip.ToString(), settings.Port, "monitor", new NoneAuthenticationMethod("monitor"))
                { Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds) };
            using var ssh = new SshClient(connection);
            string? fingerprint = null;
            ssh.HostKeyReceived += (_, args) =>
            {
                fingerprint = Convert.ToHexString(SHA256.HashData(args.HostKey));
                args.CanTrust = false;
            };
            try { await ssh.ConnectAsync(ct); }
            catch (SshException) { }
            ct.ThrowIfCancellationRequested();
            return fingerprint == null ? Result(NetworkOutcome.ProtocolError) :
                Result(NetworkOutcome.Available, new(Fingerprint: fingerprint));
        }
        if (request.Type == MonitorType.Smb)
            return Result(await ShareAsync(ip, request.Access!, settings.Share!, ct));

        using var tcp = new TcpClient(ip.AddressFamily);
        await tcp.ConnectAsync(ip, settings.Port, ct);
        using var stream = tcp.GetStream();
        using var tls = settings.UseTls ? new SslStream(stream, true) : null;
        if (tls != null)
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = request.Host }, ct);
        Stream transport = (Stream?)tls ?? stream;
        if (request.Type == MonitorType.Ldap)
            return Result(await DirectoryCheck.BindAsync(transport, request.Access, ct));
        if (request.Type != MonitorType.Smtp) return Result(NetworkOutcome.Blocked);
        return Result(await SmtpAsync(transport, ct) ? NetworkOutcome.Available : NetworkOutcome.ProtocolError);
    }

    internal static async Task<bool> SmtpAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
        async Task<bool> Expect(string code)
        {
            var line = new StringBuilder();
            var ch = new char[1];
            for (int i = 0; i < 8192 && await reader.ReadAsync(ch.AsMemory(), ct) > 0; i++)
            {
                if (ch[0] != '\n') { line.Append(ch[0]); continue; }
                var text = line.ToString().TrimEnd('\r');
                if (!text.StartsWith(code, StringComparison.Ordinal)) return false;
                if (text.Length == 3 || text[3] == ' ') return true;
                if (text[3] != '-') return false;
                line.Clear();
            }
            return false;
        }
        if (!await Expect("220")) return false;
        await stream.WriteAsync("EHLO monitor.invalid\r\n"u8.ToArray(), ct);
        if (!await Expect("250")) return false;
        await stream.WriteAsync("NOOP\r\n"u8.ToArray(), ct);
        if (!await Expect("250")) return false;
        await stream.WriteAsync("QUIT\r\n"u8.ToArray(), ct);
        return true;
    }

    // SMBLibrary is synchronous. A timed-out operation retains its slot until the client exits.
    private static readonly SemaphoreSlim Shares = new(4);
    private static async Task<NetworkOutcome> ShareAsync(IPAddress ip, ServiceAccess access, string share, CancellationToken ct)
    {
        if (!Shares.Wait(0)) return NetworkOutcome.Unavailable;
        return await Task.Run(() =>
        {
            try
            {
                var client = new SMB2Client();
                try
                {
                    ct.ThrowIfCancellationRequested();
                    if (!client.Connect(ip, SMBTransportType.DirectTCPTransport)) return NetworkOutcome.ConnectionFailed;
                    ct.ThrowIfCancellationRequested();
                    var parts = access.Username.Split('\\', 2);
                    if (client.Login(parts.Length == 2 ? parts[0] : "", parts[^1], access.Secret) != NTStatus.STATUS_SUCCESS)
                        return NetworkOutcome.AuthenticationRejected;
                    ct.ThrowIfCancellationRequested();
                    var tree = client.TreeConnect(share, out var status);
                    if (status != NTStatus.STATUS_SUCCESS || tree == null) return NetworkOutcome.ShareUnavailable;
                    tree.Disconnect();
                    client.Logoff();
                    return NetworkOutcome.Available;
                }
                finally { client.Disconnect(); }
            }
            catch (Exception) when (!ct.IsCancellationRequested) { return NetworkOutcome.ConnectionFailed; }
            finally { Shares.Release(); }
        }).WaitAsync(ct);
    }
}
