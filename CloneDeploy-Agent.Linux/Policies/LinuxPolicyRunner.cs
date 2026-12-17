using System.Net;
using System.Net.Http.Json;
using System.Text;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxPolicyRunner(AgentOptions options, IUnixScriptRunner scripts,
    Func<HttpClient, CancellationToken, Func<AgentInventory, CancellationToken, Task>?, Task> inventory)
{
    internal LinuxActivityTracker? Activity { get; init; }
    internal LinuxSessions? Sessions { get; init; }
    private const string Endpoint = "api/agent/v1/policies";
    private readonly PolicyJournal journal = new(options);
    private readonly PolicyCache cache = new(options);
    private bool startup = true;
    internal required LinuxUpdateRunner Updates { get; init; }

    public async Task RunAsync(HttpClient client, Guid device, CancellationToken ct)
    {
        foreach (var active in journal.ReadActive(device))
            Finish(active, PolicyRunResult.Failed, "Agent stopped before policy completion. Review before rerunning.", true);
        await ReportAsync(client, device, ct);

        var snapshots = await client.GetFromJsonAsync<List<AgentPolicySnapshot>>(Endpoint, ct)
            ?? throw new InvalidDataException("Missing policy list.");
        var candidates = new List<(AgentPolicySnapshot Snapshot, AgentPolicyContent Policy)>();
        foreach (var snapshot in snapshots)
        {
            try
            {
                var policy = PolicySelection.Validate(snapshot);
                var history = journal.ReadHistory(device, policy.Guid, snapshot.Hash);
                var trigger = startup ? PolicyTrigger.Startup : PolicyTrigger.Checkin;
                if (PolicySelection.IsDue(snapshot, policy, (int)trigger, history, DateTime.UtcNow))
                    candidates.Add((snapshot, policy));
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or System.Text.Json.JsonException
                or InvalidOperationException or FormatException)
            { Console.Error.WriteLine($"Ignoring invalid policy snapshot ({ex.GetType().Name})."); }
        }

        var reboots = new List<AgentPolicyContent>();
        foreach (var (snapshot, policy) in candidates.OrderBy(x => x.Policy.ExecutionPriority).ThenBy(x => x.Policy.Id))
        {
            ct.ThrowIfCancellationRequested();
            var run = new PolicyRunEntry(Guid.NewGuid(), device, snapshot, ExecutionState.Prepared,
                DateTime.UtcNow, null, null, null, false);
            journal.Save(run);
            var detail = new StringBuilder();
            PolicyRunResult result;
            try
            {
                var admission = new AgentPolicyStart(run.RunId, policy.Id, snapshot.Hash) { SupportsNotificationRecipients = true };
                using var start = await client.PostAsJsonAsync($"{Endpoint}/runs", admission, ct);
                start.EnsureSuccessStatusCode();
                var receipt = await start.Content.ReadFromJsonAsync<AgentPolicyReceipt>(ct);
                if (receipt?.RunId != run.RunId || receipt.Completed) throw new InvalidDataException("Invalid admission receipt.");
                run = run with { State = ExecutionState.Running };
                journal.Save(run);
                using var activity = Activity?.Begin(AgentActivityKind.RunningPolicy, run.RunId);
                result = await ExecuteAsync(client, run, policy, detail, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Finish(run, PolicyRunResult.Failed, "Policy interrupted during shutdown.", true);
                throw;
            }
            catch (Exception ex)
            {
                result = PolicyRunResult.Failed;
                detail.AppendLine($"Policy failed during {run.State} ({ex.GetType().Name}).");
            }
            Finish(run, result, detail.ToString());
            Console.WriteLine($"Policy {policy.Id} ({run.RunId}) {result}.");
            await ReportAsync(client, device, ct);
            if (result == PolicyRunResult.Success && policy.Settings.Number("ExecutionType") == (int)PolicyExecutionType.Install)
            {
                if (policy.Settings.Flag("RemoveInstallCache"))
                {
                    try { cache.Remove(snapshot); }
                    catch (Exception ex) { Console.Error.WriteLine($"Cache cleanup failed ({ex.GetType().Name})."); }
                }
                if (policy.Settings.Number("CompletedAction") != 0) reboots.Add(policy);
            }
            if (result == PolicyRunResult.Failed && policy.Settings.Number("ErrorAction") == (int)PolicyErrorAction.AbortRemainingPolicies)
                break;
        }
        startup = false;
        if (reboots.Count > 0) await LinuxReboot.CompleteAsync(reboots, ct);
    }

    private void Finish(PolicyRunEntry run, PolicyRunResult result, string detail, bool interrupted = false) =>
        journal.Save(run with
        {
            State = interrupted ? ExecutionState.Interrupted : ExecutionState.Completed,
            Result = (int)result, FinishedAtUtc = DateTime.UtcNow,
            Detail = string.IsNullOrWhiteSpace(detail) ? result.ToString() : detail[..Math.Min(detail.Length, 16000)]
        });

    private string UpdatePath(Guid run, Guid action) =>
        Path.Combine(options.StateDirectory, $"updates-{run:N}-{action:N}.json");

    private async Task ReportAsync(HttpClient client, Guid device, CancellationToken ct)
    {
        foreach (var (start, result) in journal.ReadReportPayloads(device))
        {
            try
            {
                using var admission = await client.PostAsJsonAsync($"{Endpoint}/runs", start, ct);
                if (admission.StatusCode == HttpStatusCode.NotFound)
                {
                    foreach (var file in Directory.EnumerateFiles(options.StateDirectory, $"updates-{start.RunId:N}-*.json"))
                        File.Delete(file);
                    journal.MarkReported(start.RunId);
                    continue;
                }
                admission.EnsureSuccessStatusCode();
                // The server only accepts update snapshots while this device's run is open.
                foreach (var file in Directory.EnumerateFiles(options.StateDirectory, $"updates-{start.RunId:N}-*.json")
                    .OrderBy(File.GetLastWriteTimeUtc))
                {
                    var action = Guid.ParseExact(Path.GetFileNameWithoutExtension(file).Split('-')[2], "N");
                    using var payload = new ByteArrayContent(await File.ReadAllBytesAsync(file, ct));
                    payload.Headers.ContentType = new("application/json");
                    using var saved = await client.PostAsync($"{Endpoint}/runs/{start.RunId}/linux-updates/{action}", payload, ct);
                    saved.EnsureSuccessStatusCode();
                    File.Delete(file);
                }
                using var response = await client.PostAsJsonAsync($"{Endpoint}/results", result, ct);
                response.EnsureSuccessStatusCode();
                journal.MarkReported(start.RunId);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            { Console.Error.WriteLine($"Policy result {start.RunId} remains queued ({ex.GetType().Name})."); }
        }
    }

    private static bool IsCustom(AgentPolicyAction action) => action.Settings.Flag("AddInventoryCollection");

    private static PolicyInventoryAction InventoryMode(AgentPolicyContent policy) =>
        policy.Settings.Flag("RunInventory") ? PolicyInventoryAction.After : (PolicyInventoryAction)policy.Settings.Number("RunInventory");

    internal static bool Supported(AgentPolicyContent policy)
    {
        var settings = policy.Settings;
        if (PolicyUserContext.UsesUserContext(settings) ||
            settings.Number("RemoteAccess") != 0 || settings.Number("ExecutionType") is < 0 or > 1 ||
            settings.Number("CompletedAction") is < 0 or > 4 || settings.Number("RunInventory") is < 0 or > 3)
            return false;
        var custom = policy.Actions.Where(IsCustom).ToList();
        var customIds = custom.Select(a => a.Guid).ToHashSet();
        if (custom.Count > InventoryCustomValue.MaximumResults || customIds.Count != custom.Count ||
            (custom.Count > 0 && InventoryMode(policy) == PolicyInventoryAction.Disabled) ||
            custom.Any(a => !UnixScriptRunner.Supports(a) || a.ConditionNextAction != null) ||
            policy.Actions.Any(a => a.ConditionNextAction is { } target && customIds.Contains(target)))
            return false;
        static bool Condition(AgentPolicyAction? guard) => guard is null ||
            (guard.Condition is null && !IsCustom(guard) && UnixScriptRunner.Supports(guard) && guard.Settings.Number("ManagedCredentialId") == 0);
        return Condition(policy.Condition) && policy.Actions.All(a =>
            a.Guid != Guid.Empty && Condition(a.Condition)
            && a.Settings.Number("ManagedCredentialId") == 0 && (a.Type switch
            {
                (int)ActionType.LinuxUpdate => a.Files.Count == 0 && LinuxUpdateRunner.ReadSettings(a.Settings) is not null,
                (int)ActionType.Script => UnixScriptRunner.Supports(a),
                (int)ActionType.Command => a.Settings.Text("Command").StartsWith('/') ||
                    a.Files.Any(f => f.Name == a.Settings.Text("Command") || "./" + f.Name == a.Settings.Text("Command")),
                (int)ActionType.File => a.Settings.Text("Destination").StartsWith('/') && a.Files.Count > 0,
                _ => false
            }));
    }

    internal static async Task CollectCustomAsync(IReadOnlyList<AgentPolicyAction> custom, Guid runId, AgentInventory snapshot,
        Func<AgentPolicyAction, CancellationToken, Task<UnixScriptResult>> execute, CancellationToken ct)
    {
        var results = new List<InventoryCustomValue>();
        foreach (var script in custom)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (script.Condition is { } guard && !(await execute(guard, ct)).Success) continue;
                var result = await execute(script, ct);
                // A bounded output buffer may contain only a prefix. Never save a partial value.
                if (!result.Success || result.Output.Length >= InventoryCustomValue.MaximumLength) continue;
                var value = result.Output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .LastOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim();
                if (!string.IsNullOrEmpty(value)) results.Add(new(script.Guid, value));
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Omit this value so the server retains the previous reading.
            }
        }
        snapshot.CustomInventory = new(runId, results);
        if (custom.Count != results.Count)
            snapshot.Warnings.Add($"Custom inventory: {custom.Count - results.Count} script(s) unavailable; previous values retained");
    }

    private async Task<PolicyRunResult> ExecuteAsync(HttpClient client, PolicyRunEntry run,
        AgentPolicyContent policy, StringBuilder log, CancellationToken ct)
    {
        if (!Supported(policy))
        {
            log.AppendLine("Unsupported Linux policy settings, condition or action. No actions executed.");
            return PolicyRunResult.NotApplicable;
        }
        var settings = policy.Settings;
        if (settings.Number("ExecutionType") == (int)PolicyExecutionType.Cache)
        {
            await cache.DownloadAsync(client, run, policy, ct);
            log.AppendLine("Policy files cached.");
            return PolicyRunResult.Success;
        }
        var content = $"{Endpoint}/runs/{run.RunId}";
        Task<UnixScriptResult> Script(AgentPolicyAction action, CancellationToken token)
        {
            action = action with { Condition = null };
            return action.Files.Count == 0 ? scripts.RunAsync(action, token) :
                UnixScriptRunner.RunFilesAsync(action, options, client, run.RunId, run.DeviceGuid, run.Snapshot.Hash, token, content);
        }

        async Task<bool> Execute(AgentPolicyAction action)
        {
            action = action with { Condition = null };
            if (action.Type == (int)ActionType.Command) action = UnixCommandRunner.Prepare(action);
            UnixScriptResult result;
            if (action.Type == (int)ActionType.LinuxUpdate)
            {
                var report = await Updates.RunAsync(LinuxUpdateRunner.ReadSettings(action.Settings), ct);
                var path = UpdatePath(run.RunId, action.Guid);
                var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(report, System.Text.Json.JsonSerializerOptions.Web);
                if (bytes.Length > 12 * 1024 * 1024) throw new InvalidDataException("Linux update report too large.");
                await File.WriteAllBytesAsync(path + ".tmp", bytes, ct);
                File.Move(path + ".tmp", path, true);
                result = new(report.Success, $"{action.Name} ({report.Manager}) {report.Detail}");
            }
            else if (action.Type == (int)ActionType.File)
                result = await new UnixFileDeployment(options).RunAsync(action, client, run.RunId,
                    run.DeviceGuid, run.Snapshot.Hash, content, ct);
            else result = await Script(action, ct);
            if (log.Length < 14000) log.AppendLine(result.Detail[..Math.Min(14000 - log.Length, result.Detail.Length)]);
            return result.Success;
        }
        static PolicyRunResult ConditionResult(int behavior) => (PolicyConditionFailedAction)behavior switch
        {
            PolicyConditionFailedAction.MarkNotApplicable => PolicyRunResult.NotApplicable,
            PolicyConditionFailedAction.MarkSkipped => PolicyRunResult.Skipped,
            PolicyConditionFailedAction.MarkSuccess => PolicyRunResult.Success,
            _ => PolicyRunResult.Failed
        };
        if (policy.Condition is { } condition && !await Execute(condition))
            return ConditionResult(settings.Number("ConditionFailedAction"));

        var mode = InventoryMode(policy);
        var ordered = policy.Actions.OrderBy(x => x.Order).ThenBy(x => x.Guid).ToList();
        var custom = ordered.Where(IsCustom).ToArray();
        ordered.RemoveAll(IsCustom);
        Task Collect() => inventory(client, ct, custom.Length == 0 ? null :
            (snapshot, token) => CollectCustomAsync(custom, run.RunId, snapshot, Script, token));
        if (mode is PolicyInventoryAction.Before or PolicyInventoryAction.Both) await Collect();
        var failed = false;
        var steps = 0;
        for (var i = 0; i < ordered.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (++steps > Math.Max(100, ordered.Count * 4)) throw new InvalidDataException("Condition jump loop.");
            var action = ordered[i];
            if (action.Condition is { } guard && !await Execute(guard))
            {
                if (action.ConditionFailedAction != (int)PolicyConditionFailedAction.GotoModule)
                    return failed ? PolicyRunResult.Failed : ConditionResult(action.ConditionFailedAction);
                var target = ordered.FindIndex(x => x.Guid == action.ConditionNextAction);
                if (target < 0) throw new InvalidDataException("Missing condition target.");
                i = target - 1;
                continue;
            }
            try { if (await Execute(action)) continue; }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            { if (log.Length < 14000) log.AppendLine($"Action {action.Guid} failed ({ex.GetType().Name})."); }
            failed = true;
            if (settings.Number("ErrorAction") != (int)PolicyErrorAction.Continue) break;
        }
        if (mode is PolicyInventoryAction.After or PolicyInventoryAction.Both) await Collect();
        if (mode != PolicyInventoryAction.Disabled) log.AppendLine("Inventory submitted.");
        if (settings.Flag("RunLoginTracker"))
        {
            var sampled = Sessions != null && await Sessions.SampleAsync(ct);
            log.AppendLine(sampled ? "Login history sampled." : "Could not sample login history.");
            if (!sampled) failed = true;
        }
        return failed ? PolicyRunResult.Failed : PolicyRunResult.Success;
    }
}
