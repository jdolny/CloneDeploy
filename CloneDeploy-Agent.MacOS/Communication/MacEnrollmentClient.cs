global using MacCycleResult = CloneDeploy_Agent.UnixCycleResult;
using System.Net.Http.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.MacOS;

public sealed class MacEnrollmentClient(MacConfiguration configuration, MacIdentity identity, string directory,
    string? hardwareUuid = null) : UnixEnrollmentClient(configuration, identity, directory, AgentPlatform.MacOS,
        "arm64", typeof(MacEnrollmentClient).Assembly.GetName().Version!.ToString(), hardwareUuid)
{
    public UserLoginJournal? UserLogins { get; init; }
    public MacLoginTracker? LoginTracker { get; init; }
    public AgentBranding Branding { get; private set; } = new();
    public AgentFeatures Features { get; private set; } = new();

    protected override async Task<IReadOnlyList<AgentUserLogin>?> GetLoginsAsync(CancellationToken ct)
    {
        if (LoginTracker is not null) await LoginTracker.SampleAsync(ct);
        return UserLogins?.Pending();
    }

    protected override async Task AfterCheckinAsync(HttpClient authenticated, Checkin result,
        IReadOnlyList<AgentUserLogin>? logins, CancellationToken ct)
    {
        if (result.UserLoginsSubmitted && logins is not null) UserLogins!.Acknowledge(logins);
        Features = result.Features ?? new();
        if (result.BrandingVersion is not null && Branding.Version != result.BrandingVersion)
        {
            try
            {
                var branding = await authenticated.GetFromJsonAsync<AgentBranding>("api/agent/v1/branding", ct);
                if (branding is not null && branding.LogoPng is not { Length: > CloneDeploy_Agent.Contracts.AgentBranding.MaximumLogoBytes }) Branding = branding;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
            { Console.Error.WriteLine("Portal branding unavailable; retrying at next check-in."); }
        }
    }
}
