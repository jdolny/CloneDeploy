using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent;

/// <summary>Runs an explicit executable using the same bounded execution as scripts.</summary>
public sealed class UnixCommandRunner(string directory) : IUnixScriptRunner
{
    internal static string Quote(string value) => "'" + value.Replace("'", "'\"'\"'") + "'";

    internal static AgentPolicyAction PrepareAttachments(AgentPolicyAction action) =>
        action.Type == (int)ActionType.Command && action.Files.Count > 0 ? Prepare(action) : action;

    internal static AgentPolicyAction Prepare(AgentPolicyAction action)
    {
        if (action.Type != (int)ActionType.Command) throw new NotSupportedException("Not a command action.");
        var s = action.Settings;
        var command = s.Text("Command");
        if (command.Length == 0 || command.IndexOfAny(['\0', '\r', '\n']) >= 0)
            throw new InvalidDataException("Invalid Unix executable name.");

        // Resolve an attached executable independently of the configured working directory.
        var body = "exec " + Quote(command) + " \"$@\"\n";
        if (!command.StartsWith('/'))
        {
            var name = command.StartsWith("./", StringComparison.Ordinal) ? command[2..] : command;
            if (name is "" or "." or ".." || name.Contains('/') || name.Contains('\\') ||
                !action.Files.Any(file => file.Name == name))
                throw new InvalidDataException("Enter an absolute executable path or the exact name of an attached file. Put arguments in the Arguments field.");

            // Only the selected, staged copy needs execute permission. Leave the cache and data files alone.
            body = "target=\"$CLONEDEPLOY_SCRIPT_ROOT\"/" + Quote(name) + "\n" +
                   "/bin/chmod u+x \"$target\" || exit 1\nexec \"$target\" \"$@\"\n";
        }
        var settings = JsonSerializer.SerializeToElement(new
        {
            ScriptType = ActionScriptType.Bash,
            ScriptContents = body,
            Arguments = s.Text("Arguments"), WorkingDirectory = s.Text("WorkingDirectory"),
            Timeout = s.Number("Timeout"), SuccessCodes = s.Text("SuccessCodes", "0"),
            RedirectStdOut = s.Flag("RedirectStdOut"), RedirectStdError = s.Flag("RedirectStdError"),
            ManagedCredentialId = s.Number("ManagedCredentialId"),
            IsCondition = s.Flag("IsCondition"), AddInventoryCollection = s.Flag("AddInventoryCollection")
        });
        return action with { Type = (int)ActionType.Script, Settings = settings };
    }

    public Task<UnixScriptResult> RunAsync(AgentPolicyAction action, CancellationToken ct) =>
        new UnixScriptRunner(directory).RunAsync(Prepare(action), ct);
}
