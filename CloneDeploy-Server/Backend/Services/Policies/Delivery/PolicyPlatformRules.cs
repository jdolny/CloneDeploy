using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data.Models;
using P = CloneDeploy_Server.Backend.Data.Models.PolicyPlatforms;

namespace CloneDeploy_Server.Backend.Services;

internal static class PolicyPlatformRules
{
    internal const P Unix = P.MacOS | P.Linux;
    internal const P Portal = P.Windows | P.MacOS;
    internal static readonly P[] Choices = [P.Windows, P.MacOS, P.Linux];
    internal static bool Valid(P platforms) => platforms != P.None && (platforms & ~P.All) == 0;
    internal static string Name(P platform) => platform == P.MacOS ? AgentPlatform.MacOS : platform.ToString();
    internal static string Labels(P mask) => string.Join(", ", Choices.Where(x => (mask & x) != 0).Select(Name));
    internal static P Parse(string? platform) => platform switch
    {
        AgentPlatform.Windows => P.Windows, AgentPlatform.MacOS => P.MacOS, AgentPlatform.Linux => P.Linux, _ => P.None
    };

    internal static P Script(ActionScriptType runtime, bool credential) => runtime switch
    {
        ActionScriptType.Bash or ActionScriptType.Zsh => credential ? P.None : Unix,
        ActionScriptType.Batch or ActionScriptType.Powershell or ActionScriptType.Powershell7 => P.Windows,
        _ => P.None
    };

    internal static P Command(string? path, bool credential, bool attached)
    {
        if (path?.StartsWith('/') == true) return credential ? P.None : Unix;
        if (credential || !attached || path is null || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
            return P.Windows;
        return path.StartsWith("./") || path.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) ? Unix : P.All;
    }

    internal static P FileCopy(string? path) => path?.StartsWith('/') == true ? Unix : P.Windows;
    internal static P Software(SoftwareActionType type, bool uninstall) =>
        type == SoftwareActionType.Pkg && !uninstall ? P.MacOS : P.Windows;
    internal static P ByType(ActionType type) => type switch
    {
        ActionType.DomainJoin or ActionType.Printer or ActionType.WindowsUpdate => P.Windows,
        ActionType.LinuxUpdate => P.Linux,
        ActionType.Notification => Portal,
        ActionType.Script or ActionType.File or ActionType.Command or ActionType.Software => P.All,
        _ => P.None
    };

    private static int Number(JsonElement settings, string key) =>
        settings.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : 0;
    private static bool Flag(JsonElement settings, string key) =>
        settings.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;
    private static string? Text(JsonElement settings, string key) =>
        settings.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal static P Supported(CompiledPolicyActionDto action)
    {
        var s = action.Settings;
        var credential = Number(s, "ManagedCredentialId") != 0;
        var command = Text(s, "Command");
        return action.Type switch
        {
            ActionType.Script => Script((ActionScriptType)Number(s, "ScriptType"), credential),
            ActionType.Software => Software((SoftwareActionType)Number(s, "Type"), Flag(s, "Uninstall")),
            ActionType.File => FileCopy(Text(s, "Destination")),
            ActionType.Command => Command(command, credential, action.Files.Any(f => f.Name == command || "./" + f.Name == command)),
            _ => ByType(action.Type)
        };
    }

    internal static P Applicable(CompiledPolicyContentDto content)
    {
        var mask = content.Platforms ?? P.All;
        var s = content.Settings;
        if (Number(s, "Trigger") is (int)PolicyTrigger.Login or (int)PolicyTrigger.SelfServiceOnly ||
            Flag(s, "RequestAgentCheckIn")) mask &= Portal;
        if (Number(s, "CompletedAction") is (int)PolicyCompletedAction.RebootIfRequired or
            (int)PolicyCompletedAction.RebootIfRequiredAndNoLogins) mask &= ~P.MacOS;
        if (content.Condition != null) mask &= Supported(content.Condition);
        return mask;
    }

    internal static P Targets(CompiledPolicyContentDto content, CompiledPolicyActionDto action) =>
        Applicable(content) & (action.Platforms ?? P.All) & Supported(action);

    internal static string? Validate(CompiledPolicyContentDto content)
    {
        if (!Valid(content.Platforms ?? P.All) || !Valid(Applicable(content)))
            return "Choose a platform compatible with the policy settings and condition.";
        var targets = content.Actions.ToDictionary(a => a.Guid, a => Targets(content, a));
        foreach (var action in content.Actions)
        {
            var selected = targets[action.Guid];
            if (!Valid(selected) || action.Platforms is { } mask && (!Valid(mask) || (mask & ~Supported(action)) != 0))
                return $"Choose compatible platforms for '{action.Name}'.";
            if (action.Condition != null && (selected & ~Supported(action.Condition)) != 0)
                return $"The condition for '{action.Name}' must support every platform selected for that action.";
            if (action.ConditionNextAction is { } next && (selected & ~targets.GetValueOrDefault(next)) != 0)
                return $"The jump target for '{action.Name}' must run on every platform selected for that action.";
        }
        return null;
    }

    // Filter the immutable published snapshot, never the mutable action catalog. Platform
    // metadata stays on the server. Admission and delivery must hash the same wire content.
    internal static CompiledPolicySnapshotDto? Project(CompiledPolicySnapshotDto snapshot, string platform, bool selfService = false)
    {
        var os = Parse(platform);
        var policy = snapshot.Policy;
        var s = policy.Settings;
        var portalOnly = Number(s, "Trigger") == (int)PolicyTrigger.SelfServiceOnly;
        if ((Applicable(policy) & os) == 0 || (selfService && (os & Portal) == 0)) return null;
        var actions = new List<CompiledPolicyActionDto>();
        foreach (var action in policy.Actions)
        {
            if (((action.Platforms ?? P.All) & Supported(action) & os) == 0) continue;
            if (action.Condition != null && (Supported(action.Condition) & os) == 0) return null;
            actions.Add(action.Platforms == null ? action : action with { Platforms = null });
        }
        if (actions.Any(a => a.ConditionNextAction is { } id && !actions.Any(t => t.Guid == id))) return null;
        // A post-install inventory refresh alone should never advertise an unavailable install.
        if (actions.Count == 0 && policy.Actions.Count != 0 && (selfService || portalOnly)) return null;
        if (actions.Count == 0 && !Flag(s, "RunInventory") && Number(s, "RunInventory") == 0 &&
            !Flag(s, "RunLoginTracker") && !Flag(s, "RequestAgentCheckIn") &&
            !(policy.Actions.Count == 0 && (Number(s, "CompletedAction") != 0 || Number(s, "RemoteAccess") != 0)))
            return null;
        if (policy.Platforms == null && actions.Count == policy.Actions.Count && policy.Actions.All(x => x.Platforms == null))
            return snapshot;
        var wire = policy with { Actions = actions, Platforms = null };
        return snapshot with { Policy = wire, Hash = PolicyActivationService.ComputeHash(wire) };
    }
}
