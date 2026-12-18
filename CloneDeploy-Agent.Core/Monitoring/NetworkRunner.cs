using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

// Linked into the server as well as Agent.Core. Only single, configured service endpoints are checked.
internal sealed class NetworkRunner(Guid device)
{
    private readonly SemaphoreSlim slots = new(4);
    public async Task<NetworkReply> InvokeAsync(NetworkRequest request)
    {
        var now = DateTimeOffset.UtcNow;
        if (device == Guid.Empty || request.DeviceGuid != device || request.Id == Guid.Empty ||
            request.ExpiresUtc <= now || request.ExpiresUtc > now.AddMinutes(1))
            return new(Guid.Empty, NetworkOutcome.Unavailable, 0);
        if (request.Settings == null && request.Host == "") return new(request.Id, NetworkOutcome.Available, 0);
        using var deadline = new CancellationTokenSource(request.ExpiresUtc - now);
        if (!await slots.WaitAsync(TimeSpan.FromSeconds(1))) return new(request.Id, NetworkOutcome.Unavailable, 0);
        try { return await RunAsync(request, deadline.Token); }
        catch (OperationCanceledException) { return new(request.Id, NetworkOutcome.Unavailable, 0); }
        finally { slots.Release(); }
    }

    internal static async Task<NetworkReply> RunAsync(NetworkRequest request, CancellationToken ct)
    {
        var s = request.Settings;
        var watch = Stopwatch.StartNew();
        NetworkReply Reply(NetworkOutcome outcome, int? value = null) => new(request.Id, outcome, watch.Elapsed.TotalMilliseconds, value);
        if (s == null || s.Validate() != null || !NetworkSettings.ValidHost(request.Host) ||
            !Enum.IsDefined(request.Type) || MonitorCatalog.Get(request.Type).Category != MonitorCategory.Network)
            return Reply(NetworkOutcome.Blocked);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(s.TimeoutSeconds));
        var token = timeout.Token;
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(request.Host, token);
            if (addresses.Length == 0) return Reply(NetworkOutcome.ResolutionFailed);
            if (request.Type == MonitorType.Dns)
            {
                bool match = string.IsNullOrWhiteSpace(s.ExpectedAddress) || addresses.Contains(IPAddress.Parse(s.ExpectedAddress));
                return Reply(match ? NetworkOutcome.Available : NetworkOutcome.AddressMismatch);
            }
            // Pin the validated address through connection establishment, including HTTPS.
            var ip = addresses.Where(NetworkSettings.Allowed)
                .OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault();
            if (ip == null) return Reply(NetworkOutcome.Blocked);
            if (request.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue)
                return await SnmpRunner.PollAsync(request, new IPEndPoint(ip, s.Port), watch, token);
            if (request.Type == MonitorType.Ping)
            {
                using var ping = new Ping();
                var result = await ping.SendPingAsync(ip, TimeSpan.FromSeconds(s.TimeoutSeconds), cancellationToken: token);
                return Reply(result.Status == IPStatus.Success ? NetworkOutcome.Available : NetworkOutcome.NoResponse);
            }
            if (request.Type is MonitorType.TcpPort or MonitorType.CertificateExpiry)
            {
                using var tcp = new TcpClient(ip.AddressFamily);
                await tcp.ConnectAsync(ip, s.Port, token);
                if (request.Type == MonitorType.TcpPort) return Reply(NetworkOutcome.Available);
                using var tls = new SslStream(tcp.GetStream());
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = request.Host }, token);
                if (tls.RemoteCertificate == null) return Reply(NetworkOutcome.InvalidCertificate);
                using var cert = new X509Certificate2(tls.RemoteCertificate);
                var days = (int)Math.Floor((cert.NotAfter.ToUniversalTime() - DateTime.UtcNow).TotalDays);
                return Reply(days <= s.CertificateDays ? NetworkOutcome.CertificateExpiring : NetworkOutcome.Available, days);
            }

            var internet = request.Type == MonitorType.Internet;
            var uri = new UriBuilder(internet || s.UseTls ? "https" : "http", request.Host, internet ? 443 : s.Port).Uri;
            var endpoint = new Uri(uri, internet ? "/" : s.Path);
            if (endpoint.Authority != uri.Authority || endpoint.Scheme != uri.Scheme) return Reply(NetworkOutcome.Blocked);
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false, UseCookies = false, UseProxy = false, MaxResponseHeadersLength = 32,
                ConnectCallback = async (context, cancel) =>
                {
                    var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    try
                    {
                        await socket.ConnectAsync(ip, context.DnsEndPoint.Port, cancel);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch { socket.Dispose(); throw; }
                }
            };
            using var client = new HttpClient(handler);
            using var response = await client.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead, token);
            var status = (int)response.StatusCode;
            if (internet ? status is < 200 or >= 400 : status != s.ExpectedStatus)
                return Reply(NetworkOutcome.UnexpectedStatus, status);
            if (!internet && !string.IsNullOrEmpty(s.ExpectedContent))
            {
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                var bytes = new byte[65536];
                int used = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken: token);
                if (!Encoding.UTF8.GetString(bytes, 0, used).Contains(s.ExpectedContent, StringComparison.Ordinal))
                    return Reply(NetworkOutcome.ContentMissing);
            }
            return Reply(NetworkOutcome.Available);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Reply(NetworkOutcome.NoResponse); }
        catch (AuthenticationException) { return Reply(NetworkOutcome.InvalidCertificate); }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.SecureConnectionError)
        { return Reply(NetworkOutcome.InvalidCertificate); }
        catch (SocketException e) when (e.SocketErrorCode is SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain)
        { return Reply(NetworkOutcome.ResolutionFailed); }
        catch (Exception e) when (e is SocketException or HttpRequestException or IOException)
        { return Reply(NetworkOutcome.ConnectionFailed); }
        catch (Exception e) when (e is PingException or NotSupportedException or UnauthorizedAccessException)
        { return Reply(NetworkOutcome.Unavailable); }
    }
}
