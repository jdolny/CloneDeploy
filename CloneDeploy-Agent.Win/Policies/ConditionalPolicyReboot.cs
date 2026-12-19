using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent;

internal sealed record WindowsRestartState(string BootId, bool WindowsUpdateRequired, bool ServicingPending,
    bool? PendingFileRenames, bool UpdateBusy);
internal sealed record ConditionalRebootDecision(bool Reboot, string Reason);

// This state records a requirement, never authorization to reboot. Each attempt needs
// a newly successful, eligible policy and fresh machine/window/session checks.
internal sealed class ConditionalPolicyReboot(string stateDirectory, ILogger? logger = null)
{
    internal Func<WindowsRestartState> ReadState { get; set; } = ReadWindowsState;
    internal Func<string> ReadBootId { get; set; } = WindowsBootId;
    internal Func<bool> HasUsers { get; set; } = WindowsLoggedInUsers.HasLoggedOnUsers;
    internal Func<DateTime> LocalNow { get; set; } = () => DateTime.Now;
    private string? requiredThisBoot;
    private string Marker => Path.Combine(stateDirectory, "policy-restart-required.txt");

    internal void RecordRequired()
    {
        requiredThisBoot = ReadBootId();
        var temporary = Marker + ".tmp";
        File.WriteAllText(temporary, requiredThisBoot);
        File.Move(temporary, Marker, true);
    }

    internal ConditionalRebootDecision Evaluate(AgentPolicyContent policy)
    {
        try
        {
            var mode = (PolicyCompletedAction)policy.Settings.Number("CompletedAction");
            if (mode is not (PolicyCompletedAction.RebootIfRequired or PolicyCompletedAction.RebootIfRequiredAndNoLogins))
                return new(false, "Not a conditional reboot policy.");
            var state = ReadState();
            var recorded = requiredThisBoot ?? (File.Exists(Marker) ? File.ReadAllText(Marker) : null);
            var actionRequired = recorded == state.BootId;
            logger?.LogInformation(
                "Policy {Policy} conditional reboot check: Windows Update required={WindowsUpdateRequired}, CBS reboot pending={ServicingPending}, pending file renames (log only)={PendingFileRenames}, policy action required this boot={ActionRequired}, Windows Update busy={UpdateBusy}",
                policy.Guid, state.WindowsUpdateRequired, state.ServicingPending,
                state.PendingFileRenames?.ToString() ?? "Unknown", actionRequired, state.UpdateBusy);
            if (state.UpdateBusy) return new(false, "Restart deferred: Windows Update installation or uninstallation is in progress.");
            if (!state.WindowsUpdateRequired && !state.ServicingPending && !actionRequired)
                return new(false, "No restart is required.");
            // Read the clock after the machine check, which may take time.
            var now = LocalNow();
            var window = PolicyStartWindow.Read(policy.Settings);
            if (window is not null ? window.OpeningDate(now) is null : !PolicySelection.WithinWindow(policy.StartWindow, policy.EndWindow, now))
                return new(false, "Restart deferred: the policy's allowed window is closed.");
            if (mode == PolicyCompletedAction.RebootIfRequiredAndNoLogins && HasUsers())
                return new(false, "Restart deferred: users are logged in.");
            return new(true, "Restart required; conditional reboot checks passed.");
        }
        catch (Exception ex)
        {
            return new(false, $"Restart deferred: could not determine safe restart state ({ex.GetType().Name}).");
        }
    }

    private static string WindowsBootId()
    {
        using var search = new ManagementObjectSearcher("SELECT LastBootUpTime FROM Win32_OperatingSystem");
        using var results = search.Get();
        foreach (ManagementObject item in results)
        {
            using (item)
                if (item["LastBootUpTime"] is string value && !string.IsNullOrWhiteSpace(value)) return value;
        }
        throw new InvalidOperationException("Windows boot identity is unavailable.");
    }

    private static WindowsRestartState ReadWindowsState()
    {
        dynamic? installer = null;
        dynamic? system = null;
        try
        {
            installer = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Installer", true)!);
            system = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.SystemInfo", true)!);
            var busy = (bool)installer!.IsBusy;
            var required = (bool)system!.RebootRequired;
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var servicing = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            return new(WindowsBootId(), required, servicing is not null, ReadPendingFileRenames(machine), busy);
        }
        finally
        {
            if (system is not null) Marshal.FinalReleaseComObject(system);
            if (installer is not null) Marshal.FinalReleaseComObject(installer);
        }
    }

    private static bool? ReadPendingFileRenames(RegistryKey machine)
    {
        // Diagnostic only. An unreadable value must not block a required restart.
        try
        {
            using var session = machine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
            return session?.GetValue("PendingFileRenameOperations") is string[] { Length: > 0 };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }
}
