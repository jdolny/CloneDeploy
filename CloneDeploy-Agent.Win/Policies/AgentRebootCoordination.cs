using System.Diagnostics;
using System.Management;
using System.Net.Http.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent;

// No queued reboot and no retry timer. Only the availability/recovery heartbeat repeats.
public sealed class AgentRebootCoordination(AgentOptions options, AgentIdentity identity,
    ILogger<AgentRebootCoordination> logger) : BackgroundService
{
    private readonly AgentHttpClientPool http = new(options);
    private readonly ConditionalPolicyReboot windows = new(options.StateDirectory);

    public async Task<AgentRebootDecision> RequestAsync(string operation, CancellationToken ct)
    {
        try
        {
            if (operation is "reboot" or "imaging")
            {
                if (windows.ReadState().UpdateBusy)
                    return new(false, true, "Restart deferred: Windows Update installation or uninstallation is in progress.");
            }
            var started = Stopwatch.GetTimestamp();
            var result = await SendAsync(operation, ct);
            // Do not act on a response held up in transit or by process suspension.
            if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(10))
                return new(false, true, "Restart deferred: coordination approval arrived too late. Review the group before retrying.");
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning("Restart coordination unavailable ({Error})", ex.GetType().Name);
            return new(false, true, "Restart deferred: coordination could not be confirmed with the server.");
        }
    }

    private async Task<AgentRebootDecision> SendAsync(string operation, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var certificate = identity.GetClientCertificate() ?? throw new IOException("Agent certificate unavailable.");
        using var client = http.Create(certificate);
        using var response = await client.PostAsJsonAsync("api/agent/v1/reboot-coordination",
            new AgentRebootRequest(ManagementDateTimeConverter.ToDateTime(windows.ReadBootId()).ToUniversalTime().ToString("O"), operation), timeout.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<AgentRebootDecision>(timeout.Token)
            ?? throw new IOException("Invalid coordination response.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { if (identity.State.DeviceGuid is not null) await SendAsync("heartbeat", stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogDebug("Coordination heartbeat unavailable ({Error})", ex.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
    public override void Dispose() { http.Dispose(); base.Dispose(); }
}
