using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxDeviceWork(UnixStateStore store, UnixIdentity identity, AgentOptions options,
    Func<CancellationToken, Task<AgentInventory>> collect)
{
    private sealed record InventoryStamp(Guid Device, DateTimeOffset Submitted);
    private LinuxPolicyRunner? policies;

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<Guid, AgentInventoryReceipt> completed = [];

    internal async Task<AgentInventoryReceipt> RequestInventoryAsync(AgentInventoryRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (request.RequestId == Guid.Empty || request.DeviceGuid != identity.State.DeviceGuid ||
            request.ExpiresAtUtc <= now || request.ExpiresAtUtc > now.AddMinutes(10))
            return new(request.RequestId, false, "Invalid or expired inventory request.");
        if (!await gate.WaitAsync(0, ct)) return new(request.RequestId, false, "Device work already in progress.");
        try
        {
            if (completed.TryGetValue(request.RequestId, out var receipt)) return receipt;
            await RunCoreAsync(true, ct);
            if (completed.Count >= 128) completed.Remove(completed.Keys.First());
            return completed[request.RequestId] = new(request.RequestId, true, "Inventory saved.");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Console.Error.WriteLine($"Requested inventory failed ({ex.GetType().Name}).");
            return new(request.RequestId, false, "Inventory failed. Check the agent log.");
        }
        finally { gate.Release(); }
    }

    public async Task RunAsync(bool inventoryOnly, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try { await RunCoreAsync(inventoryOnly, ct); }
        finally { gate.Release(); }
    }

    private async Task RunCoreAsync(bool inventoryOnly, CancellationToken ct)
    {
        var device = identity.State.DeviceGuid ?? throw new InvalidOperationException("Missing device identity.");
        using var certificate = identity.GetClientCertificate() ?? throw new InvalidOperationException("Missing certificate.");
        using var handler = new HttpClientHandler();
        AgentServerTrust.Configure(handler, options);
        handler.ClientCertificates.Add(certificate);
        using var client = new HttpClient(new SiteDownloadClient(new AgentResponseVerification(handler, options)))
        {
            BaseAddress = options.GetServerUri(), Timeout = TimeSpan.FromMinutes(2),
            MaxResponseContentBufferSize = ServerSignatures.MaximumControlBytes
        };

        async Task SubmitAsync(HttpClient http, CancellationToken token)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(3));
            var snapshot = await collect(deadline.Token);
            await AgentInventorySubmission.SendAsync(http, snapshot, deadline.Token);
            store.Save("inventory.json", new InventoryStamp(device, DateTimeOffset.UtcNow));
            Console.WriteLine($"Inventory saved. Unavailable sections: {string.Join(", ", snapshot.Warnings.DefaultIfEmpty("none"))}.");
        }

        if (inventoryOnly)
        {
            await SubmitAsync(client, ct);
            return;
        }
        try
        {
            var stamp = store.Read<InventoryStamp>("inventory.json");
            var now = DateTimeOffset.UtcNow;
            if (stamp?.Device != device || stamp.Submitted > now || stamp.Submitted <= now.AddDays(-1))
                await SubmitAsync(client, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        { Console.Error.WriteLine($"Inventory failed ({ex.GetType().Name}). Retrying on next check-in."); }
        policies ??= new LinuxPolicyRunner(options, SubmitAsync);
        await policies.RunAsync(client, device, ct);
    }
}
