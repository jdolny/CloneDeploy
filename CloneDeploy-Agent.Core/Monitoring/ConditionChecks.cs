using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

internal sealed record CheckResult(MonitorSeverity? Level, string? Detail = null, string? FileHash = null);

internal sealed class ConditionChecks(string directory)
{
    private readonly SecurityChecks security = new(directory);
    private static readonly SemaphoreSlim Slots = new(3);

    internal async Task<CheckResult> ReadAsync(Guid device, AgentMonitor rule, MonitorSettings settings, CancellationToken ct,
        LogChecks? logs = null)
    {
        await Slots.WaitAsync(ct);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(settings is ScriptCheckSettings script ? script.TimeoutSeconds : 30));
            var token = deadline.Token;
            if (logs != null) return await logs.ReadAsync(token);
            if (MonitorCatalog.Get(rule.Type).Category == MonitorCategory.Security)
                return await security.ReadAsync(device, rule, (ConditionSettings)settings, token);
            if (settings is ScriptCheckSettings custom)
            {
                var result = await ScriptAsync(rule.Script!, token);
                return ScriptResult(custom, result.Code, result.Text);
            }

            var condition = (ConditionSettings)settings;
            if (condition is NamedCheckSettings named)
            {
                var running = rule.Type == MonitorType.ProcessMissing ? ProcessRunning(named.Name) :
                    await ServiceRunningAsync(named.Name, token);
                return new(running ? null : condition.Severity, named.Name);
            }

            var file = ((FileCheckSettings)settings).Path;
            if (!Path.IsPathFullyQualified(file) || OperatingSystem.IsWindows() &&
                (file.Length < 3 || !char.IsAsciiLetter(file[0]) || file[1] != ':')) throw new InvalidDataException();
            try
            {
                var attributes = File.GetAttributes(file);
                if ((attributes & FileAttributes.Directory) != 0) return new(condition.Severity, "Expected a file.");
                if (rule.Type == MonitorType.FileMissing) return new(null, file);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
                // Do not follow a FIFO or device node from a privileged service.
                if (!OperatingSystem.IsWindows() && (await RunAsync(Start("/bin/test", "-f", file), token)).Code != 0)
                    throw new InvalidDataException();
                await using var input = new FileStream(file, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(input, token));
                return await CompareAsync(device, rule, file, condition.Severity, hash, token);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return new(condition.Severity, "File missing");
            }
        }
        finally { Slots.Release(); }
    }

    private async Task<CheckResult> CompareAsync(Guid device, AgentMonitor rule, string file, MonitorSeverity severity, string hash, CancellationToken ct)
    {
        var root = Path.Combine(directory, "monitor-baselines");
        Directory.CreateDirectory(root);
        // Timing and severity edits change the revision, but must never approve a file change.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file)));
        var path = Path.Combine(root, $"{device:N}-{rule.Id}-{key}");
        var saved = File.Exists(path) ? await File.ReadAllTextAsync(path, ct) : null;
        var baseline = rule.AcceptedHash ?? saved ?? hash;
        if (saved != baseline)
        {
            var temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllTextAsync(temp, baseline, ct);
                File.Move(temp, path, overwrite: rule.AcceptedHash != null);
            }
            finally { File.Delete(temp); }
        }
        return hash == baseline ? new(null, "File matches baseline") : new(severity, $"SHA-256 {hash}", hash);
    }

    internal static CheckResult ScriptResult(ScriptCheckSettings settings, int code, string text) => code switch
    {
        0 => new(null, text),
        1 => new(MonitorSeverity.Warning, text),
        2 => new(MonitorSeverity.Critical, text),
        3 => new(settings.ErrorSeverity, $"Unknown. {text}"),
        _ => new(settings.ErrorSeverity, $"Execution error (exit {code}). {text}")
    };

    private static bool ProcessRunning(string name)
    {
        if (OperatingSystem.IsWindows() && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        var matches = Process.GetProcessesByName(name);
        foreach (var process in matches) process.Dispose();
        return matches.Length != 0;
    }

    private static async Task<bool> ServiceRunningAsync(string name, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsServiceStatus.Running(name);
        }
        if (OperatingSystem.IsMacOS())
        {
            var status = await RunAsync(Start("/bin/launchctl", "print", "system/" + name), ct);
            return status.Code == 0 && status.Text.Contains("state = running", StringComparison.Ordinal);
        }
        var active = await RunAsync(Start("/usr/bin/systemctl", "is-active", "--", name), ct);
        return active.Code == 0 && active.Text.Trim() == "active";
    }

    private static ProcessStartInfo Start(string exe, params string[] args)
    {
        var start = new ProcessStartInfo(exe);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return start;
    }

    private async Task<(int Code, string Text)> ScriptAsync(MonitorScript script, CancellationToken ct)
    {
        if (script.Contents.Length is 0 or > MonitorScript.MaxLength) throw new InvalidDataException();
        var root = Path.Combine(directory, "monitor-runs");
        for (var parent = Path.GetFullPath(root); parent != null; parent = Path.GetDirectoryName(parent))
            if (Directory.Exists(parent) && File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException();
        var work = Path.Combine(root, Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(work);
        else Directory.CreateDirectory(work, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            var batch = script.Runtime == ActionScriptType.Batch;
            var path = Path.Combine(work, OperatingSystem.IsWindows() ? batch ? "check.cmd" : "check.ps1" : "check.sh");
            ProcessStartInfo start;
            if (OperatingSystem.IsWindows())
            {
                var exe = script.Runtime switch
                {
                    ActionScriptType.Batch => Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    ActionScriptType.Powershell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    ActionScriptType.Powershell7 => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe"),
                    _ => throw new InvalidDataException()
                };
                start = new ProcessStartInfo(exe)
                {
                    WorkingDirectory = string.IsNullOrWhiteSpace(script.WorkingDirectory) ? work : script.WorkingDirectory,
                    Arguments = batch ? $"/d /s /c \"\"{path}\" {script.Arguments}\"" :
                        $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{path}\" {script.Arguments}"
                };
            }
            else
            {
                var settings = JsonSerializer.SerializeToElement(new { ScriptType = (int)script.Runtime,
                    ScriptContents = script.Contents, script.Arguments, script.WorkingDirectory });
                var action = new AgentPolicyAction(Guid.Empty, "", (int)ActionType.Script, 0, settings, null, 0, null, []);
                start = UnixScriptRunner.Prepare(action, path, work);
            }
            if (!Path.IsPathFullyQualified(start.WorkingDirectory)) throw new InvalidDataException();
            await File.WriteAllTextAsync(path, OperatingSystem.IsWindows() ? script.Contents : script.Contents.Replace("\r\n", "\n"),
                new UTF8Encoding(OperatingSystem.IsWindows() && !batch), ct);
            return await RunAsync(start, ct);
        }
        finally { Directory.Delete(work, true); }
    }

    internal static async Task<(int Code, string Text)> RunAsync(ProcessStartInfo start, CancellationToken ct)
    {
        start.UseShellExecute = false;
        start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.CreateNoWindow = true;
        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            process.StandardInput.Close();
            var output = Drain(process.StandardOutput, 512);
            var errors = Drain(process.StandardError, 0);
            await Task.WhenAll(output, errors, process.WaitForExitAsync(ct)).WaitAsync(ct);
            return (process.ExitCode, await output);
        }
        catch
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            throw;
        }

        async Task<string> Drain(StreamReader reader, int limit)
        {
            var text = new StringBuilder();
            var buffer = new char[4096];
            while (await reader.ReadAsync(buffer.AsMemory(), ct) is var count && count > 0)
                text.Append(buffer, 0, Math.Min(count, limit - text.Length));
            return text.ToString();
        }
    }
}
