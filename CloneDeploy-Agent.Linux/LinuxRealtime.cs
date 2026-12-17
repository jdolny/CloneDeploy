using System.Security.Cryptography.X509Certificates;
using CloneDeploy_Agent.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxRealtime(UnixIdentity identity, AgentOptions options, LinuxDeviceWork work) : IAsyncDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly AgentCheckinSignal signal = new();
    private readonly LinuxAgentLog logs = new();
    private readonly SemaphoreSlim taskSignal = new(0, 1);
    private int regular;
    private volatile bool allowTasks;
    private Task? listener;
    private Task? worker;

    public void Start(bool allowDeployments)
    {
        allowTasks = allowDeployments;
        listener ??= ListenAsync(stop.Token);
        worker ??= DeployAsync(stop.Token);
    }

    public void RequestTasks(bool checkin)
    {
        if (!allowTasks) return;
        if (checkin) Interlocked.Exchange(ref regular, 1);
        try { taskSignal.Release(); }
        catch (SemaphoreFullException) { }
    }

    private async Task DeployAsync(CancellationToken ct)
    {
        while (true)
        {
            await taskSignal.WaitAsync(ct);
            var checkin = Interlocked.Exchange(ref regular, 0) != 0;
            if (!allowTasks) continue;
            try
            {
                if (!await work.RunTasksAsync(checkin, ct)) continue;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Console.Error.WriteLine($"Device tasks will retry ({ex.GetType().Name}).");
            }
            await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(15, 46)), ct);
            RequestTasks(checkin);
        }
    }

    public async Task WaitAsync(TimeSpan delay, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(delay);
        try { await signal.WaitAsync(timeout.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
    }

    private async Task ListenAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var state = identity.State;
                var device = state.DeviceGuid!.Value;
                using var cert = identity.GetClientCertificate() ?? throw new InvalidDataException("Missing certificate.");
                var uri = new Uri(options.GetServerUri(), AgentHubProtocol.Route.TrimStart('/'));
                await using var connection = new HubConnectionBuilder().WithUrl(uri, transport =>
                {
                    transport.Transports = HttpTransportType.WebSockets;
                    (transport.ClientCertificates ??= new X509CertificateCollection()).Add(cert);
                    transport.HttpMessageHandlerFactory = inner =>
                    {
                        var http = (HttpClientHandler)inner;
                        AgentServerTrust.Configure(http, options);
                        return new AgentResponseVerification(http, options);
                    };
                    transport.WebSocketFactory = async (context, token) =>
                        await AgentResponseVerification.ConnectSocketAsync(context.Uri, options, cert, token);
                }).Build();
                await using var terminal = new LinuxTerminal(options, identity);
                connection.Closed += _ => terminal.StopAsync();
                connection.On<AgentTerminalRequest, AgentTerminalReply>(AgentHubProtocol.Terminal,
                    request => terminal.Start(request, device));
                connection.On<AgentLogRequest, AgentLogReply>(AgentHubProtocol.ReadLog,
                    request => logs.ReadAsync(request, device, ct));
                connection.On<AgentDeviceToolRequest, AgentDeviceToolReply>(AgentHubProtocol.DeviceTools,
                    request => work.PowerAsync(request, ct));
                connection.On(AgentHubProtocol.TasksAvailable, () => RequestTasks(false));
                connection.On<AgentCheckinCommand, AgentCheckinReceipt>(AgentHubProtocol.CheckInNow, request =>
                    request.ExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(1)
                        ? new(request.RequestId, false) : signal.Receive(request, device));
                connection.On<AgentInventoryRequest, AgentInventoryReceipt>(AgentHubProtocol.CollectInventory,
                    request => work.RequestInventoryAsync(request, ct));

                while (identity.State.CertificatePem == state.CertificatePem)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(TimeSpan.FromSeconds(15));
                    if (connection.State == HubConnectionState.Disconnected) await connection.StartAsync(timeout.Token);
                    await connection.InvokeAsync(AgentHubProtocol.Heartbeat, timeout.Token);
                    await Task.Delay(TimeSpan.FromSeconds(15), ct);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Console.Error.WriteLine($"Live connection unavailable ({ex.GetType().Name}). Retrying.");
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { await Task.WhenAll(listener ?? Task.CompletedTask, worker ?? Task.CompletedTask); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally { taskSignal.Dispose(); stop.Dispose(); }
    }
}
