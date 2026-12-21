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
        if (request is { Type: MonitorType.Dns, Settings.Dns: not null, Host: "", DnsQueryName: { } queryName })
            request = request with { Host = queryName };
        if (request is { Host: "", ServiceHost: { } serviceHost }) request = request with { Host = serviceHost };
        var s = request.Settings;
        var watch = Stopwatch.StartNew();
        NetworkReply Reply(NetworkOutcome outcome, int? value = null) => new(request.Id, outcome, watch.Elapsed.TotalMilliseconds, value);
        if (s == null || s.Validate() != null || !s.ValidFor(request.Type) ||
            (request.Access == null ? s.NeedsAccess(request.Type) : !s.CanUseAccess(request.Type) || string.IsNullOrEmpty(request.Access.Secret)) || (request.Type == MonitorType.Dns && s.Dns != null ? !s.Dns.ValidName(request.Host) : !NetworkSettings.ValidHost(request.Host)) ||
            !Enum.IsDefined(request.Type) || MonitorCatalog.Get(request.Type).Category != MonitorCategory.Network)
            return Reply(NetworkOutcome.Blocked);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(s.TimeoutSeconds));
        var token = timeout.Token;
        try
        {
            if (request.Type == MonitorType.Dns && s.Dns != null)
                return await DnsRunner.QueryAsync(request, s.Dns, watch, token);
            var addresses = await Dns.GetHostAddressesAsync(request.Host, token);
            if (addresses.Length == 0) return Reply(NetworkOutcome.ResolutionFailed);
            if (request.Type == MonitorType.Dns)
            {
                bool match = string.IsNullOrWhiteSpace(s.ExpectedAddress) || addresses.Contains(IPAddress.Parse(s.ExpectedAddress));
                return Reply(match ? NetworkOutcome.Available : NetworkOutcome.AddressMismatch) with
                    { DnsAnswers = addresses.Select(a => a.ToString()).Distinct().Order().ToArray() };
            }
            // Pin the validated address through connection establishment, including HTTPS.
            var ip = addresses.Where(NetworkSettings.Allowed)
                .OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault();
            if (ip == null) return Reply(NetworkOutcome.Blocked);
            if (request.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue)
                return await SnmpRunner.PollAsync(request, new IPEndPoint(ip, s.Port), watch, token);
            if (NetworkSettings.ServiceOnly(request.Type))
                return await ServiceRunner.RunAsync(request, ip, watch, token);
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
                if (request.Type == MonitorType.TcpPort)
                {
                    if (string.IsNullOrEmpty(s.Banner)) return Reply(NetworkOutcome.Available);
                    return Reply(await ServiceRunner.ContainsAsync(tcp.GetStream(), s.Banner, token)
                        ? NetworkOutcome.Available : NetworkOutcome.BannerMismatch);
                }
                return await CheckCertificateAsync(tcp.GetStream(), request, watch, token);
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
            foreach (var (name, value) in s.HeaderPairs())
                if (!client.DefaultRequestHeaders.TryAddWithoutValidation(name, value)) return Reply(NetworkOutcome.Blocked);
            if (request.Access is { } access)
            {
                if (access.Secret.Any(char.IsControl)) return Reply(NetworkOutcome.Blocked);
                client.DefaultRequestHeaders.Authorization = s.Authentication == WebAuthentication.Basic
                    ? new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{access.Username}:{access.Secret}")))
                    : new("Bearer", access.Secret);
            }
            using var response = await ServiceRunner.GetAsync(client, endpoint, s.FollowRedirects, token);
            if (response == null) return Reply(NetworkOutcome.RedirectRejected);
            var status = (int)response.StatusCode;
            if (internet ? status is < 200 or >= 400 : status != s.ExpectedStatus)
                return Reply(NetworkOutcome.UnexpectedStatus, status);
            if (!internet && (!string.IsNullOrEmpty(s.ExpectedContent) || !string.IsNullOrEmpty(s.JsonPath)))
            {
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                var bytes = new byte[string.IsNullOrEmpty(s.JsonPath) ? 65536 : 65537];
                int used = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken: token);
                if (!string.IsNullOrEmpty(s.JsonPath) && (used > 65536 || !ServiceRunner.Matches(bytes.AsMemory(0, used), s)))
                    return Reply(NetworkOutcome.JsonMismatch);
                if (!string.IsNullOrEmpty(s.ExpectedContent) && !Encoding.UTF8.GetString(bytes, 0, used).Contains(s.ExpectedContent, StringComparison.Ordinal))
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
        catch (Exception e) when (e is FormatException or PingException or NotSupportedException or UnauthorizedAccessException)
        { return Reply(NetworkOutcome.Unavailable); }
    }

    internal static async Task<NetworkReply> CheckCertificateAsync(Stream stream, NetworkRequest request,
        Stopwatch watch, CancellationToken token)
    {
        ServiceInfo? info = null;
        string? subject = null;
        DateTimeOffset? expires = null;
        int? days = null;
        NetworkReply Result(NetworkOutcome outcome) => new(request.Id, outcome, watch.Elapsed.TotalMilliseconds,
            days, CertificateSubject: subject, CertificateExpiresUtc: expires, Info: info);

        // Record the presented leaf even when validation fails. Never accept a TLS policy error.
        using var tls = new SslStream(stream, leaveInnerStreamOpen: true, (_, certificate, _, errors) =>
        {
            if (certificate == null) return false;
            using var leaf = new X509Certificate2(certificate);
            info = new(leaf.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256),
                new string(leaf.Issuer.Where(c => !char.IsControl(c)).Take(1024).ToArray()),
                !errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch));
            expires = leaf.NotAfter.ToUniversalTime();
            days = (int)Math.Floor((expires.Value - DateTimeOffset.UtcNow).TotalDays);
            var name = leaf.Subject;
            if (string.IsNullOrWhiteSpace(name)) name = leaf.GetNameInfo(X509NameType.DnsName, false);
            subject = new string(name.Where(c => !char.IsControl(c)).Take(1024).ToArray());
            return errors == SslPolicyErrors.None;
        });
        try
        {
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = request.Host }, token);
        }
        catch (AuthenticationException) { return Result(NetworkOutcome.InvalidCertificate); }
        if (days == null) return Result(NetworkOutcome.InvalidCertificate);
        return Result(days <= request.Settings!.CertificateDays ? NetworkOutcome.CertificateExpiring : NetworkOutcome.Available);
    }
}
