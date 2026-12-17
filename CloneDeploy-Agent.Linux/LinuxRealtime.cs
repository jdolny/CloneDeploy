using System.Security.Cryptography.X509Certificates;
using CloneDeploy_Agent.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxRealtime(UnixIdentity identity, AgentOptions options, LinuxDeviceWork work) : IAsyncDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly AgentCheckinSignal signal = new();
    private Task? listener;

    public void Start() => listener ??= ListenAsync(stop.Token);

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
        try { if (listener is not null) await listener; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally { stop.Dispose(); }
    }
}
