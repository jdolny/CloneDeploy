using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal static class LinuxReboot
{
    internal static bool Eligible(AgentPolicyContent policy, DateTime now, bool required, bool noSessions)
    {
        var window = PolicyStartWindow.Read(policy.Settings);
        if (window is not null ? window.OpeningDate(now) is null : !PolicySelection.WithinWindow(policy.StartWindow, policy.EndWindow, now))
            return false;
        return (PolicyCompletedAction)policy.Settings.Number("CompletedAction") switch
        {
            PolicyCompletedAction.Reboot => true,
            PolicyCompletedAction.RebootIfNoLogins => noSessions,
            PolicyCompletedAction.RebootIfRequired => required,
            PolicyCompletedAction.RebootIfRequiredAndNoLogins => required && noSessions,
            _ => false
        };
    }

    public static async Task CompleteAsync(List<AgentPolicyContent> policies, CancellationToken ct)
    {
        var required = File.Exists("/run/reboot-required");
        var noSessions = false;
        if (policies.Any(p => p.Settings.Number("CompletedAction") is 2 or 4))
        {
            try
            {
                var sessions = await LinuxTools.RunAsync("/usr/bin/loginctl", ct, "list-sessions", "--no-legend", "--no-pager");
                noSessions = string.IsNullOrWhiteSpace(sessions);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            { Console.Error.WriteLine("Unable to verify sessions. Skipping no-login reboot requests."); }
        }
        if (!policies.Any(p => Eligible(p, DateTime.Now, required, noSessions)))
        {
            Console.WriteLine("No reboot currently eligible.");
            return;
        }
        Console.WriteLine("Requesting policy reboot.");
        await LinuxTools.RunAsync("/usr/bin/systemctl", ct, "reboot", "--no-block");
    }
}
