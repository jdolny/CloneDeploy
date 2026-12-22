using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using CloneDeploy_Agent.Contracts;
namespace CloneDeploy_Agent;

public sealed record UnixCycleResult(string Status, TimeSpan RetryAfter, Guid? DeviceGuid = null, AgentUpdateOffer? Update = null, string? LinuxReleaseVersion = null, MonitoringConfiguration? Monitoring = null);

public abstract class UnixEnrollmentClient(UnixConfiguration configuration, UnixIdentity identity, string directory,
    string platform, string architecture, string clientVersion, string? hardwareUuid) : IDisposable
{
    private readonly AgentHttpClientPool http = new(configuration.Options(directory, enrolled: identity.State.CertificatePem is not null));
    protected virtual Task<IReadOnlyList<AgentUserLogin>?> GetLoginsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AgentUserLogin>?>(null);
    protected virtual Task AfterCheckinAsync(HttpClient authenticated, Checkin result,
        IReadOnlyList<AgentUserLogin>? logins, CancellationToken ct) => Task.CompletedTask;

    private const int MinimumRetrySeconds = 10;
    private const int MaximumRetrySeconds = 3600;
    private const int MaximumCheckinSeconds = 86400;
    private const int MaximumCheckinResponseBytes = 256 * 1024;

    private sealed record Enrollment(int SchemaVersion, Guid DeviceGuid, string CertificatePem, string CaCertificatePem);
    private sealed record Pending(int SchemaVersion, Guid RequestId, string Status, int RetryAfterSeconds);
    protected sealed record Checkin(int SchemaVersion, Guid DeviceGuid, int CheckinIntervalSeconds, string? Platform = null, AgentUpdateOffer? MacUpdate = null, string? BrandingVersion = null, AgentFeatures? Features = null, bool UserLoginsSubmitted = false, AgentCertificateRenewal? CertificateRenewal = null, string? LinuxReleaseVersion = null, System.Text.Json.JsonElement? LinuxUpdate = null, MonitoringConfiguration? Monitoring = null);
    public async Task<UnixCycleResult> RunOnceAsync(CancellationToken ct)
    {
        if (identity.State.CertificatePem is null)
        {
            using var client = http.Create();
            var macs = NetworkInterface.GetAllNetworkInterfaces().Where(x => x.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
                .Select(x => x.GetPhysicalAddress().ToString()).Where(x => x.Length == 12).Distinct().Take(64).ToArray();
            using var response = await client.PostAsJsonAsync("api/agent/v1/enroll", new
            {
                configuration.ProvisioningKey, identity.State.DeviceName, identity.State.InstallationId, identity.State.CsrPem,
                identity.State.RequestReset, HardwareUuid = hardwareUuid, MacAddresses = macs
            }, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) return RateLimited(response);
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                var reset = identity.State.RequestReset;
                var message = await EnrollmentDiagnostics.ConflictAsync(response.Content, reset, ct);
                if (reset) throw new HttpRequestException(message, null, response.StatusCode);
                Console.Error.WriteLine(message);
                identity.ResetEnrollment();
                http.Invalidate();
                return new("RecoveryRequested", TimeSpan.FromSeconds(1));
            }
            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                var pending = await response.Content.ReadFromJsonAsync<Pending>(ct) ?? throw new InvalidDataException("Empty enrollment response.");
                if (pending.SchemaVersion != 1 || pending.RequestId == Guid.Empty || pending.Status is not ("PendingApproval" or "PendingPreProvision" or "PendingReset"))
                    throw new InvalidDataException("Unsupported pending enrollment response.");
                return new(pending.Status, TimeSpan.FromSeconds(Math.Clamp(pending.RetryAfterSeconds, MinimumRetrySeconds, MaximumRetrySeconds)));
            }
            RequireSuccess(response, "Enrollment");
            var enrollment = await response.Content.ReadFromJsonAsync<Enrollment>(ct) ?? throw new InvalidDataException("Empty enrollment response.");
            if (enrollment.SchemaVersion != 1) throw new InvalidDataException("Unsupported enrollment response version.");
            identity.AcceptCertificate(enrollment.DeviceGuid, enrollment.CertificatePem, enrollment.CaCertificatePem);
        }
        AgentCertificateLifecycle.ThrowIfExpired(identity.State.CertificatePem);
        using var certificate = identity.GetClientCertificate() ?? throw new InvalidDataException("Missing agent certificate.");
        using var authenticated = http.Create(certificate);
        authenticated.MaxResponseContentBufferSize = MaximumCheckinResponseBytes;
        var logins = await GetLoginsAsync(ct);
        using var checkin = await authenticated.PostAsJsonAsync("api/agent/v1/check-in", new
        {
            ComputerName = Environment.MachineName,
            ClientVersion = clientVersion, Architecture = architecture, Platform = platform,
            UserLogins = logins, CertificateRenewalCsr = identity.PrepareRenewal(),
            SupportsLinuxPackageUpdates = platform == AgentPlatform.Linux,
            SupportsPerformanceMonitoring = true, SupportsMonitorChecks = true, SupportsSecurityChecks = true, SupportsLogChecks = true, SupportsSecurityDetections = platform == AgentPlatform.Linux, SupportsCertificateRenewal = true, SupportsMacPackageUpdates = platform == AgentPlatform.MacOS
        }, ct);
        if (checkin.StatusCode == HttpStatusCode.TooManyRequests) return RateLimited(checkin);
        RequireSuccess(checkin, "Check-in");
        var result = await checkin.Content.ReadFromJsonAsync<Checkin>(ct) ?? throw new InvalidDataException("Empty check-in response.");
        if (result.SchemaVersion != 1 || result.DeviceGuid != identity.State.DeviceGuid)
            throw new InvalidDataException("Check-in response does not match this device.");
        if (result.Platform != platform)
            throw new InvalidDataException($"Expected a {platform} check-in response. Check server compatibility.");
        identity.CompleteRenewal();
        if (result.CertificateRenewal is { } renewal)
        {
            identity.AcceptRenewal(renewal);
            http.Invalidate();
        }
        await AfterCheckinAsync(authenticated, result, logins, ct);
        return new("CheckedIn", TimeSpan.FromSeconds(Math.Clamp(result.CheckinIntervalSeconds, MinimumRetrySeconds, MaximumCheckinSeconds)), result.DeviceGuid,
            platform == AgentPlatform.MacOS ? result.MacUpdate : null,
            platform == AgentPlatform.Linux ? result.LinuxReleaseVersion : null, result.Monitoring);
    }
    private static UnixCycleResult RateLimited(HttpResponseMessage response)
    {
        var delay = response.Headers.RetryAfter?.Delta ?? response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow ?? TimeSpan.FromMinutes(1);
        return new("RateLimited", TimeSpan.FromSeconds(Math.Clamp(delay.TotalSeconds, MinimumRetrySeconds, MaximumRetrySeconds)));
    }
    private static void RequireSuccess(HttpResponseMessage response, string operation)
    {
        if (response.StatusCode == HttpStatusCode.OK) return;
        var guidance = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Check the provisioning key or enrolled device certificate. Identity was retained.",
            HttpStatusCode.Forbidden => "Review the device and approval request on the server. Identity was retained.",
            HttpStatusCode.Conflict => "Review the existing device and reset request on the server. Identity was retained.",
            _ => "Check server availability and configuration."
        };
        // Never echo response bodies or enrollment secrets into the daemon log.
        throw new HttpRequestException($"{operation} returned HTTP {(int)response.StatusCode}. {guidance}", null, response.StatusCode);
    }
    internal HttpClient MonitoringClient(Guid device)
    {
        using var certificate = identity.GetClientCertificate() ?? throw new IOException("Missing monitoring identity.");
        if (identity.State.DeviceGuid != device) throw new IOException("Monitoring identity changed.");
        return http.Create(certificate);
    }

    public void Dispose() => http.Dispose();
}
