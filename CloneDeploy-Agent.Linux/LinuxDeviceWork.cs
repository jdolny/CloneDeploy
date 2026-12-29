using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxDeviceWork(UnixStateStore store, UnixIdentity identity, AgentOptions options,
    Func<CancellationToken, Task<AgentInventory>> collect)
{
    private sealed record InventoryStamp(Guid Device, DateTimeOffset Submitted);
    private sealed record MetadataStamp(string Manager, DateTimeOffset Refreshed);
    private static int MetadataMinutes =>
        int.TryParse(Environment.GetEnvironmentVariable("CLONEDEPLOY_METADATA_CACHE_MINUTES"), out var value)
            && value is >= 0 and <= 10080 ? value : 360;

    private LinuxPolicyRunner? policies;
    private LinuxTaskRunner? tasks;
    internal LinuxActivityTracker Activity { get; } = new();
    internal LinuxSessions Sessions { get; init; } = new(new UserLoginJournal(options, caseSensitive: true));
    internal LinuxPower Power { get; init; } = new();
    internal IUnixScriptRunner Scripts { get; init; } = new UnixScriptRunner(options.StateDirectory);
    internal bool UpdateStarted { get; private set; }
    internal LinuxUpdateRunner Updates { get; init; } = new(LinuxUpdateRunner.Detect(), LinuxTools.PackageAsync);

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<Guid, AgentInventoryReceipt> completed = [];

    internal async Task<AgentInventoryReceipt> RequestInventoryAsync(AgentInventoryRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (request.RequestId == Guid.Empty || request.DeviceGuid != identity.State.DeviceGuid ||
            request.ExpiresAtUtc <= now || request.ExpiresAtUtc > now.AddMinutes(10))
            return new(request.RequestId, false, "Invalid or expired inventory request.");
        if (UpdateStarted || Power.Pending || !await gate.WaitAsync(0, ct)) return new(request.RequestId, false, "Device work already in progress.");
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

    public async Task RunAsync(bool inventoryOnly, CancellationToken ct, string? preparedVersion = null, LinuxRelease? offer = null)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (!Power.Pending) await RunCoreAsync(inventoryOnly, ct, preparedVersion, offer);
        }
        finally { gate.Release(); }
    }

    internal async Task<AgentDeviceToolReply> PowerAsync(AgentDeviceToolRequest request, CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct))
            return AgentDeviceToolReply.Result(request.RequestId, false, "Device work is in progress.");
        try
        {
            if (UpdateStarted) return AgentDeviceToolReply.Result(request.RequestId, false, "Agent update in progress.");
            return await Power.ExecuteAsync(request, identity.State.DeviceGuid ?? Guid.Empty, ct);
        }
        finally { gate.Release(); }
    }

    internal async Task<bool> RunTasksAsync(bool regular, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (Power.Pending || UpdateStarted) return false;
            var device = identity.State.DeviceGuid ?? throw new InvalidOperationException("Missing device identity.");
            using var certificate = identity.GetClientCertificate() ?? throw new InvalidOperationException("Missing certificate.");
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            AgentServerTrust.Configure(handler, options);
            handler.ClientCertificates.Add(certificate);
            using var client = new HttpClient(new SiteDownloadClient(new AgentResponseVerification(handler, options)))
            {
                BaseAddress = options.GetServerUri(), Timeout = TimeSpan.FromMinutes(1),
                MaxResponseContentBufferSize = ServerSignatures.MaximumControlBytes
            };
            tasks ??= new LinuxTaskRunner(options, Scripts) { Activity = Activity };
            return await tasks.RunAsync(client, device, regular, ct);
        }
        finally { gate.Release(); }
    }

    private async Task CollectUpdatesAsync(AgentInventory snapshot, CancellationToken ct)
    {
        const string stampPath = "repository-metadata.json";
        try
        {
            var now = DateTimeOffset.UtcNow;
            var stamp = store.Read<MetadataStamp>(stampPath);
            var refresh = stamp is null || stamp.Manager != Updates.Manager || stamp.Refreshed > now ||
                stamp.Refreshed <= now.AddMinutes(-MetadataMinutes);
            var report = await Updates.RunAsync(new(LinuxUpdateMode.Scan, "", "", refresh, 1), ct);
            if (report.Success)
            {
                if (refresh) store.Save(stampPath, new MetadataStamp(Updates.Manager, now));
            }
            else
            {
                snapshot.Warnings.Add("Linux updates");
                Console.Error.WriteLine(report.Detail);
                if (!refresh) store.Save(stampPath, new MetadataStamp(Updates.Manager, DateTimeOffset.MinValue));
            }
            snapshot.LinuxUpdateScan = report.Success ? report : report with { Pending = null };
            // Query advisory applicability after the normal repository metadata refresh.
            await Updates.CollectAdvisoriesAsync(snapshot, ct);
            // An oversized optional section must not prevent hardware and software submission.
            if (System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(snapshot, System.Text.Json.JsonSerializerOptions.Web).Length > 10 * 1024 * 1024)
            {
                snapshot.LinuxUpdateScan = null;
                snapshot.Warnings.Add("Linux update list too large");
                if (snapshot.Software != null && System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(snapshot, System.Text.Json.JsonSerializerOptions.Web).Length > 10 * 1024 * 1024)
                {
                    foreach (var item in snapshot.Software)
                        if (item.Linux is { Manager: "rpm" } rpm) item.Linux = rpm with { Updates = null };
                    snapshot.Warnings.Add("Linux package evidence too large");
                }
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            snapshot.Warnings.Add("Linux updates");
            Console.Error.WriteLine($"Update scan unavailable ({ex.GetType().Name}).");
        }
    }

    private async Task RunCoreAsync(bool inventoryOnly, CancellationToken ct, string? preparedVersion = null, LinuxRelease? offer = null)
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

        async Task SubmitAsync(HttpClient http, CancellationToken token,
            Func<AgentInventory, CancellationToken, Task>? collectCustom = null)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(3));
            using var activity = Activity.Begin(AgentActivityKind.CollectingInventory);
            var snapshot = await collect(deadline.Token);
            if (collectCustom != null) await collectCustom(snapshot, token);
            // Bound the optional scan independently so a slow repository cannot cancel the upload.
            await CollectUpdatesAsync(snapshot, token);
            using var upload = CancellationTokenSource.CreateLinkedTokenSource(token);
            upload.CancelAfter(TimeSpan.FromMinutes(2));
            await AgentInventorySubmission.SendAsync(http, snapshot, upload.Token);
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
        if (!LinuxEnrollmentClient.CanRunPolicies(LinuxEnrollmentClient.InstalledVersion, preparedVersion))
        {
            if (offer != null && preparedVersion != null)
            {
                UpdateStarted = await new LinuxAgentUpdater(store).TryInstallAsync(client, offer, preparedVersion, ct);
                if (UpdateStarted) return;
            }
            Console.Error.WriteLine($"Policies paused. Installed Linux agent {LinuxEnrollmentClient.InstalledVersion} is older than the prepared release or the release version is invalid.");
            return;
        }
        policies ??= new LinuxPolicyRunner(options, Scripts, SubmitAsync) { Updates = Updates, Activity = Activity, Sessions = Sessions };
        using var evaluation = Activity.Begin(AgentActivityKind.EvaluatingPolicies);
        await policies.RunAsync(client, device, ct);
    }
}
