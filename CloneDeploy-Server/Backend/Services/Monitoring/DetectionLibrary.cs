using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record DetectionFile(int Version, string Name, MonitorType Type, string SettingsJson)
{
    public MonitorSettings Read()
    {
        if (Version != 1 || Name is not { Length: > 0 and <= 100 } || Name.Any(char.IsControl) ||
            SettingsJson is not { Length: > 0 and <= 16384 } ||
            Type is not (MonitorType.SecurityEvent or MonitorType.SecurityJournal or MonitorType.SecurityWeb))
            throw new InvalidDataException();
        var settings = MonitorCatalog.Decode(Type, SettingsJson);
        if (settings is not IDetection || settings.Validate() != null) throw new InvalidDataException();
        return settings;
    }
}

public static class DetectionLibrary
{
    public static List<DetectionFile> BuiltIn(MonitorType type)
    {
        var items = new List<DetectionFile>();
        void Add(string name, MonitorSettings settings)
        {
            ((IDetection)settings).Preset = name;
            ((IDetection)settings).Authentication = name.StartsWith("Failed ", StringComparison.Ordinal) ||
                name == "Repeated HTTP authentication failures";
            items.Add(new(1, name, type, MonitorCatalog.Encode(settings)));
        }
        if (type == MonitorType.SecurityEvent)
        {
            void Event(string name, int id, string channel = "Security", int count = 1, string field = "",
                string pattern = "", DetectionGroup group = DetectionGroup.All) =>
                Add(name, new SecurityEventSettings { Channel = channel, EventId = id, Count = count, Field = field,
                    Pattern = pattern, GroupBy = group });
            Event("Account locked out", 4740);
            Event("Security audit log cleared", 1102);
            Event("Audit policy changed", 4719);
            Event("User account created", 4720);
            Event("Local administrators group member added", 4732, field: "TargetSid", pattern: "^S-1-5-32-544$");
            Event("Failed logins by username", 4625, count: 10, group: DetectionGroup.Username);
            Event("Failed RDP logins by IP", 4625, count: 10, field: "LogonType", pattern: "^10$", group: DetectionGroup.SourceIp);
            Event("Defender threat detected", 1116, "Microsoft-Windows-Windows Defender/Operational");
            Event("Defender real-time protection disabled", 5001, "Microsoft-Windows-Windows Defender/Operational");
            Event("Suspicious PowerShell script block", 4104, "Microsoft-Windows-PowerShell/Operational",
                field: "ScriptBlockText", pattern: @"(?i)\b(?:FromBase64String|Invoke-Expression|DownloadString)\b");
            Event("Service installed", 7045, "System");
            Event("Scheduled task created", 4698);
            Event("Scheduled task updated", 4702);
        }
        if (type == MonitorType.SecurityJournal)
        {
            void Journal(string name, string pattern, int count, DetectionGroup group = DetectionGroup.All, string identifier = "") =>
                Add(name, new SecurityJournalSettings { RegexMatch = true, Pattern = pattern, Count = count,
                    GroupBy = group, Identifier = identifier });
            // Adapted from CrowdSecurity's anchored sshd parser. See CrowdSecurity-LICENSE.txt.
            Journal("Failed SSH logins by IP",
                @"^Failed (?:password|publickey|keyboard-interactive/pam) for (?:invalid user )?(?<user>\S+) from (?<ip>[0-9a-fA-F.:]+) port \d+ ssh\d+(?:: .*)?$", 10, DetectionGroup.SourceIp, "sshd");
            Journal("Successful SSH login as root", @"^Accepted \S+ for root from (?<ip>[0-9a-fA-F.:]+) port \d+", 1, DetectionGroup.SourceIp, "sshd");
            Journal("Failed sudo authentication", @"(?i)(?:incorrect password attempts?|authentication failure)", 5, identifier: "sudo");
            Journal("Unauthorized sudo attempt", @"(?i)(?:not in sudoers|not allowed to execute)", 1, identifier: "sudo");
            Journal("SELinux access denied", @"(?i)\bavc:\s+denied\b", 5);
            Journal("Local account created", @"^new user: name=(?<user>[^, ]+)", 1, DetectionGroup.Username, "useradd");
        }
        if (type == MonitorType.SecurityWeb)
        {
            void Web(string name, string pattern, int count, WebField field = WebField.Request) =>
                Add(name, new SecurityWebSettings { Path = "/var/log/nginx/access.log", Pattern = pattern, RegexMatch = true,
                    Count = count, Field = field, GroupBy = DetectionGroup.SourceIp });
            Web("Repeated HTTP authentication failures", "^(401|403)$", 20, WebField.Status);
            Web("Excessive HTTP 404 responses", "^404$", 50, WebField.Status);
            Web("Possible directory traversal", @"\.\.[/\\]", 3);
            Web("Possible SQL injection", @"(?i)\b(?:union\s+(?:all\s+)?select|information_schema|sleep\s*\()", 3);
            Web("Possible cross-site scripting", @"(?i)(?:<script\b|javascript:|onerror\s*=)", 3);
            Web("Sensitive file requests", @"(?i)/(?:\.env|\.git/|etc/passwd|wp-config\.php|web\.config|\.htpasswd)", 3);
            Web("Common vulnerability probes", @"(?i)/(?:phpmyadmin|wp-admin|wp-login\.php|vendor/phpunit|cgi-bin/|actuator/)", 10);
            Web("Scanner user agent", @"(?i)\b(?:nikto|sqlmap|nuclei|zgrab|masscan|wpscan)\b", 3, WebField.UserAgent);
        }
        return items;
    }
}

public sealed partial class MonitoringAdministration
{
    public Task<ServiceResult<List<DetectionTemplate>>> DetectionsAsync(MonitorType type) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<List<DetectionTemplate>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<List<DetectionTemplate>>.Ok(await db.Set<DetectionTemplate>().AsNoTracking()
            .Where(t => t.Type == type).OrderBy(t => t.Name).ToListAsync());
    }, logger);

    public Task<ServiceResult> SaveDetectionAsync(DetectionFile file) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        var settings = file.Read();
        ((IDetection)settings).Preset = file.Name.Trim();
        if (string.IsNullOrWhiteSpace(file.Name) || DetectionLibrary.BuiltIn(file.Type).Any(d => d.Name == file.Name.Trim()))
            return ServiceResult.Fail("Monitoring.Invalid");
        await using var db = await factory.CreateContextAsync();
        db.Add(new DetectionTemplate { Name = file.Name.Trim(), Type = file.Type, SettingsJson = MonitorCatalog.Encode(settings) });
        await db.SaveChangesAsync();
        return ServiceResult.Ok();
    }, logger, mapError: MapError);

    public Task<ServiceResult> DeleteDetectionAsync(int id) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return await db.Set<DetectionTemplate>().Where(t => t.Id == id).ExecuteDeleteAsync() == 1
            ? ServiceResult.Ok() : ServiceResult.Fail(Conflict);
    }, logger);
}
