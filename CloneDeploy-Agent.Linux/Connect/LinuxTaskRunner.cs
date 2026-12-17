using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxTaskRunner(AgentOptions options, IUnixScriptRunner scripts)
{
    private const string Endpoint = "api/agent/v1/tasks";
    private readonly DeviceTaskJournal journal = new(options);

    internal async Task<bool> RunAsync(HttpClient client, Guid device, bool regular, CancellationToken ct)
    {
        foreach (var saved in journal.Pending(device))
        {
            var run = saved;
            if (run.State == ExecutionState.Prepared)
            {
                if (!await StartAsync(client, run, ct)) continue;
                run = Finish(run, false, "Agent stopped during admission before execution.");
            }
            else if (run.State == ExecutionState.Running)
                run = Finish(run, false, "Agent stopped during execution. Review the device before retrying.", true);
            await ReportAsync(client, run, ct);
        }

        for (var index = 0; index < 100; index++)
        {
            using var response = await client.PostAsJsonAsync($"{Endpoint}/claim", new AgentTaskClaim(regular), ct);
            if (response.StatusCode == HttpStatusCode.NoContent) return false;
            if (response.StatusCode == HttpStatusCode.TooManyRequests) return true;
            response.EnsureSuccessStatusCode();
            var offer = await response.Content.ReadFromJsonAsync<AgentTaskOffer>(ct);
            if (offer is null || offer.TaskId == Guid.Empty || offer.LeaseToken == Guid.Empty ||
                offer.LeaseExpiresAtUtc <= DateTime.UtcNow || journal.HasExecution(offer.TaskId))
                throw new InvalidDataException("Invalid, expired or repeated task offer.");

            var run = new DeviceTaskRun(offer.TaskId, offer.LeaseToken, device, ExecutionState.Prepared, DateTime.UtcNow);
            journal.Save(run);
            if (!await StartAsync(client, run, ct)) continue;
            run = run with { State = ExecutionState.Running };
            journal.Save(run);
            Console.WriteLine($"Starting device task {run.TaskId}.");
            using var execution = CancellationTokenSource.CreateLinkedTokenSource(ct);
            using var heartbeat = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var renew = RenewAsync(client, run, execution, heartbeat.Token);
            try
            {
                using var activity = Activity?.Begin(AgentActivityKind.RunningTask, run.TaskId);
                var result = await ExecuteAsync(client, run, offer, execution.Token);
                execution.Token.ThrowIfCancellationRequested();
                run = Finish(run, result.Success, result.Detail);
            }
            catch (OperationCanceledException)
            {
                run = Finish(run, false, "Execution interrupted or lease lost. Review the device before retrying.", true);
            }
            catch (Exception ex)
            {
                run = Finish(run, false, ex is InvalidDataException or NotSupportedException
                    ? ex.Message : $"Action failed ({ex.GetType().Name}).");
            }
            finally
            {
                heartbeat.Cancel();
                await renew;
            }
            Console.WriteLine($"Device task {run.TaskId} finished. Success: {run.Success}.");
            await ReportAsync(client, run, ct);
            if (run.State == ExecutionState.Interrupted) return false;
        }
        return true;
    }

    private async Task<bool> StartAsync(HttpClient client, DeviceTaskRun run, CancellationToken ct)
    {
        using var start = await client.PostAsJsonAsync($"{Endpoint}/{run.TaskId}/start", new AgentTaskLease(run.LeaseToken), ct);
        if (start.StatusCode == HttpStatusCode.Conflict)
        {
            journal.Save(run with { State = ExecutionState.Abandoned, Reported = true });
            return false;
        }
        start.EnsureSuccessStatusCode();
        return true;
    }

    private DeviceTaskRun Finish(DeviceTaskRun run, bool success, string detail, bool interrupted = false)
    {
        if (string.IsNullOrWhiteSpace(detail)) detail = success ? "Completed." : "Failed.";
        run = run with { Success = success, FinishedAtUtc = DateTime.UtcNow, Detail = detail[..Math.Min(detail.Length, 4000)],
            State = interrupted ? ExecutionState.Interrupted : ExecutionState.Completed };
        journal.Save(run);
        return run;
    }

    private async Task ReportAsync(HttpClient client, DeviceTaskRun run, CancellationToken ct)
    {
        var result = new AgentTaskResult(run.LeaseToken, run.Success == true, run.Detail!, run.State == ExecutionState.Interrupted);
        using var response = await client.PostAsJsonAsync($"{Endpoint}/{run.TaskId}/result", result, ct);
        if (response.StatusCode != HttpStatusCode.Conflict) response.EnsureSuccessStatusCode();
        journal.Save(run with { Reported = true });
    }

    private static async Task RenewAsync(HttpClient client, DeviceTaskRun run, CancellationTokenSource execution, CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            while (await timer.WaitForNextTickAsync(ct))
            {
                using var reply = await client.PostAsJsonAsync($"{Endpoint}/{run.TaskId}/heartbeat", new AgentTaskLease(run.LeaseToken), ct);
                reply.EnsureSuccessStatusCode();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception) { execution.Cancel(); }
    }

    internal LinuxActivityTracker? Activity { get; init; }

    private async Task<UnixScriptResult> ExecuteAsync(HttpClient client, DeviceTaskRun run, AgentTaskOffer offer, CancellationToken ct)
    {
        using var snapshot = JsonDocument.Parse(offer.ActionJson);
        var raw = snapshot.RootElement.GetProperty("Action");
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw.GetRawText())));
        if (snapshot.RootElement.GetProperty("SchemaVersion").GetInt32() != 1 ||
            !hash.Equals(offer.ContentHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Task snapshot version or hash mismatch.");
        var action = raw.Deserialize<AgentPolicyAction>() ?? throw new InvalidDataException("Missing action.");
        if (action.Guid == Guid.Empty || action.Condition != null || action.Settings.Flag("AddInventoryCollection") ||
            action.Settings.Flag("IsCondition") || action.Settings.Number("ManagedCredentialId") != 0)
            throw new NotSupportedException("Unsupported standalone action settings.");
        if (action.Type == (int)ActionType.Command) action = UnixCommandRunner.Prepare(action);
        var file = action.Type == (int)ActionType.File;
        if (!file && !UnixScriptRunner.Supports(action)) throw new NotSupportedException("Unsupported Linux action type.");
        ct.ThrowIfCancellationRequested();
        if (!file && action.Files.Count == 0) return await scripts.RunAsync(action, ct);

        var path = $"{Endpoint}/{run.TaskId}";
        client.DefaultRequestHeaders.Add("X-Task-Lease", run.LeaseToken.ToString());
        try
        {
            return file
                ? await new UnixFileDeployment(options).RunAsync(action, client, run.TaskId, run.DeviceGuid, hash, path, ct)
                : await UnixScriptRunner.RunFilesAsync(action, options, client, run.TaskId, run.DeviceGuid, hash, ct, path);
        }
        finally { client.DefaultRequestHeaders.Remove("X-Task-Lease"); }
    }
}
