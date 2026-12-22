using System.Runtime.InteropServices;
using CloneDeploy_Agent;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Agent.Linux;

const string directory = "/var/lib/clonedeploy";
if (args is ["--verify-installer" or "--verify-upgrade", var installer])
{
    try
    {
        await LinuxAgentUpdater.VerifyInstallerAsync(installer, args[0] == "--verify-upgrade", default);
        return 0;
    }
    catch (Exception ex) { Report(ex); return 1; }
}
if (!OperatingSystem.IsLinux() || geteuid() != 0)
{
    Console.Error.WriteLine("Run the CloneDeploy Linux agent as root on Linux.");
    return 1;
}
if (args is ["--terminal-child", var tty]) return LinuxPseudoTerminal.RunChild(tty);
if (args is not ([] or ["--once"] or ["--inventory"] or ["--status"] or ["--configure", _]))
{
    Console.Error.WriteLine("Usage: CloneDeploy-Agent.Linux [--configure enrollment.json | --once | --inventory | --status]");
    return 1;
}

using var stop = new CancellationTokenSource();
using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Shutdown);
using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Shutdown);
try
{
    using var store = new UnixStateStore(directory, readOnly: args is ["--status"]);
    if (args is ["--configure", var path])
    {
        store.ConfigurePackage(Path.GetFullPath(path), requireEmbeddedCa: true);
        Console.WriteLine("Configuration saved.");
        return 0;
    }
    if (args is ["--status"])
    {
        var state = store.Read<UnixIdentityState>("identity.json");
        Console.WriteLine(state?.DeviceGuid is { } id ? $"Enrolled device {id}" : "Awaiting enrollment");
        return 0;
    }

    var config = store.Read<UnixConfiguration>("configuration.json")
        ?? throw new InvalidOperationException("Run --configure enrollment.json first.");
    using var identity = new UnixIdentity(store, config);
    var options = config.Options(directory, enrolled: identity.State.CertificatePem is not null);
    var work = new LinuxDeviceWork(store, identity, options, LinuxInventory.CollectAsync);
    using var client = new LinuxEnrollmentClient(config, identity, store) { Sessions = work.Sessions };
    await using var live = new LinuxRealtime(identity, options, work);
    if (args is ["--inventory"])
    {
        await work.RunAsync(inventoryOnly: true, stop.Token);
        return 0;
    }
    await using var monitoring = new CloneDeploy_Agent.Monitoring.PerformanceWorker(client.MonitoringClient, Console.Error.WriteLine, store.DirectoryPath);
    var backoff = 15;
    while (!stop.IsCancellationRequested)
    {
        TimeSpan delay;
        try
        {
            UnixCycleResult result;
            using (work.Activity.Begin(AgentActivityKind.CheckingIn))
                result = await client.RunOnceAsync(stop.Token);
            delay = result.RetryAfter;
            Console.WriteLine($"{result.Status}. Next attempt in {delay.TotalSeconds:0}s.");
            if (args is ["--once"]) return result.Status == "CheckedIn" ? 0 : 2;
            if (result.Status != "RateLimited") monitoring.Configure(result.DeviceGuid ?? Guid.Empty, result.Monitoring);
            backoff = 15;
            if (result.Status == "CheckedIn")
            {
                live.Start(LinuxEnrollmentClient.CanRunPolicies(LinuxEnrollmentClient.InstalledVersion, result.LinuxReleaseVersion));
                try
                {
                    await work.RunAsync(inventoryOnly: false, stop.Token, result.LinuxReleaseVersion, client.Update);
                    // Allow the transient installer to stop us. Resume polling if it failed before the stop.
                    if (work.UpdateStarted) delay = TimeSpan.FromMinutes(2);
                }
                catch (Exception ex) when (!stop.IsCancellationRequested) { Report(ex); }
                live.RequestTasks(true);
            }
        }
        catch (Exception ex) when (!stop.IsCancellationRequested)
        {
            Report(ex);
            if (args is ["--once"]) return 1;
            delay = TimeSpan.FromSeconds(backoff + Random.Shared.Next(6));
            backoff = Math.Min(backoff * 2, 900);
        }
        await live.WaitAsync(delay, stop.Token);
    }
    return 0;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
catch (Exception ex)
{
    Report(ex);
    return 1;
}

void Shutdown(PosixSignalContext context)
{
    context.Cancel = true;
    stop.Cancel();
}

static void Report(Exception error)
{
    // Never log raw configuration, response bodies or JSON parser input.
    var detail = error switch
    {
        HttpRequestException { StatusCode: { } code } => $"HTTP {(int)code}. Check device approval and credentials.",
        HttpRequestException => "Check connectivity and server certificate trust.",
        OperationCanceledException => "Request timed out.",
        InvalidDataException or InvalidOperationException => error.Message,
        _ => error.GetType().Name
    };
    Console.Error.WriteLine($"CloneDeploy agent error: {detail}");
}

[DllImport("libc")]
static extern uint geteuid();
