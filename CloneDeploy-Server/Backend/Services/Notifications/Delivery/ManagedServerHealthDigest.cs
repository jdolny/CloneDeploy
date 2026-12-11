using System.Text;

namespace CloneDeploy_Server.Backend.Services;

/// <summary>Formats the weekly managed-server snapshot separately from general fleet warnings.</summary>
internal static class ManagedServerHealthDigest
{
    internal static int Append(StringBuilder body, IReadOnlyList<DashboardServerHealthDto> servers,
        IReadOnlyList<DashboardCertificateDto> certificates, bool canViewUpdates, DateTime now, string dashboardUrl)
    {
        var attention = 0;
        body.AppendLine().AppendLine("Managed Server Health")
            .AppendLine("=====================")
            .AppendLine($"{servers.Count:N0} provisioned, non-archived Windows servers.")
            .AppendLine($"Snapshot: {now:yyyy-MM-dd HH:mm} UTC. Based on reported inventory and agent check-ins.");

        void Metric(string title, Func<DashboardServerHealthDto, bool?> state)
        {
            var affected = servers.Count(s => state(s) == true);
            var unknown = servers.Count(s => state(s) is null);
            attention += affected + unknown;
            body.AppendLine($"  - {title}: {affected:N0} servers; {unknown:N0} unknown");
        }

        Metric("Low disk space (less than 10% free)", s =>
            s.InventoryStale(now) || s.VolumeCount == 0 ? null : s.LowVolumes.Count > 0);
        Metric("Windows Update reboot required", s => s.UpdatesUnknown(now) ? null : s.RebootRequired);
        if (canViewUpdates)
            Metric("Missing approved updates", s => s.UpdatesUnknown(now) || s.MissingUpdates is null ? null : s.MissingUpdates > 0);
        var expiringServers = certificates.Where(c => c.ExpiresUtc > now && c.ExpiresUtc <= now.AddDays(30))
            .SelectMany(c => c.Servers).Select(s => s.Id).ToHashSet();
        Metric("Certificates expiring within 30 days", s =>
            s.InventoryStale(now) ? null : expiringServers.Contains(s.Id));
        Metric("Overdue check-ins (24 hours or never)", s => s.LastCheckin is null || s.LastCheckin < now.AddHours(-24));
        Metric("Stale or missing inventory (7 days)", s => s.InventoryStale(now));
        body.AppendLine("Unknown means missing, stale or unsuccessful inventory, not a healthy result.")
            .AppendLine("Update/reboot checks use Windows Update inventory; other inventory checks use the last general inventory.")
            .AppendLine("Review server details: " + dashboardUrl);

        var unique = certificates.Where(c => c.ExpiresUtc != default && c.ExpiresUtc <= now.AddDays(30))
            .GroupBy(c => c.Thumbprint, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Certificate = g.OrderBy(c => c.ExpiresUtc).First(),
                Servers = g.SelectMany(c => c.Servers).DistinctBy(s => s.Id).ToList()
            }).OrderBy(c => c.Certificate.ExpiresUtc).ThenBy(c => c.Certificate.Thumbprint).ToList();
        body.AppendLine().AppendLine($"Certificates expiring or expired: {unique.Count:N0} unique certificates")
            .AppendLine("Local Computer Personal store only. Certificates may no longer be in use.");
        attention += unique.Count;
        foreach (var item in unique.Take(10))
        {
            var c = item.Certificate;
            var expired = c.ExpiresUtc <= now;
            var days = Math.Ceiling(Math.Abs((c.ExpiresUtc - now).TotalDays));
            var stale = item.Servers.Count(s => s.LastInventory is null || s.LastInventory < now.AddDays(-7));
            body.AppendLine($"  - {Line(c.Subject)}")
                .AppendLine($"    Friendly name: {Line(c.FriendlyName ?? "—")}")
                .AppendLine($"    {(expired ? "Expired" : "Expires")}: {c.ExpiresUtc:yyyy-MM-dd HH:mm} UTC | {days:N0} days {(expired ? "overdue" : "remaining")}")
                .AppendLine($"    Servers: {item.Servers.Count:N0} ({stale:N0} with stale or missing inventory)")
                .AppendLine($"    Thumbprint: {Line(c.Thumbprint)}");
        }
        if (unique.Count > 10) body.AppendLine($"  ... and {unique.Count - 10:N0} more certificates");
        body.AppendLine("Review certificates and their servers: " + dashboardUrl)
            .AppendLine("Outstanding issues are included again in each weekly summary until the reported inventory changes.");
        return attention;
    }

    private static string Line(string value) => value.Replace('\r', ' ').Replace('\n', ' ');
}
