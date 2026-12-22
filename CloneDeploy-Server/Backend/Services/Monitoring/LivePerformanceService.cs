using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using Microsoft.AspNetCore.SignalR;

namespace CloneDeploy_Server.Backend.Services;

public sealed class LivePerformanceService(SharedResourceAccess access, AgentConnectionService connections,
    AgentServerInstance server, IHubContext<AgentHub> hub, TimeProvider clock, ILogger<LivePerformanceService> logger)
{
    public Task<ServiceResult<LivePerformanceReply>> ReadAsync(int deviceId, Guid deviceGuid, CancellationToken ct) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await access.AllowedAsync(Constants.Permissions.DeviceView) ||
            !await access.AllowedAsync(Constants.Permissions.MonitoringView))
            return ServiceResult<LivePerformanceReply>.Fail("SharedResource.Forbidden");
        var socket = await connections.FindActiveAsync(deviceId, ct);
        if (socket == null) return ServiceResult<LivePerformanceReply>.Fail("Monitoring.Offline");
        if (socket.ServerInstanceId != server.Id) return ServiceResult<LivePerformanceReply>.Fail("Monitoring.OtherInstance");
        var request = new LivePerformanceRequest(Guid.NewGuid(), deviceGuid, clock.GetUtcNow().AddSeconds(10));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            var result = await hub.Clients.Client(socket.ConnectionId).InvokeAsync<LivePerformanceReply>(
                AgentHubProtocol.LivePerformance, request, deadline.Token);
            if (result != null && result.Valid(request.RequestId)) return ServiceResult<LivePerformanceReply>.Ok(result);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is OperationCanceledException or HubException or IOException)
        {
            logger.LogDebug("Performance request for device {Device} failed ({Error})", deviceId, ex.GetType().Name);
        }
        return ServiceResult<LivePerformanceReply>.Fail("Monitoring.Unavailable");
    }, logger, "Monitoring.Unavailable");
}
