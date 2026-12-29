using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Services.Scheduler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public record WatchProduct(string Vendor, string Product)
{
    public static string Normalize(string value) => new(value.Where(c => char.IsLetterOrDigit(c) || c is '+' or '#').Select(char.ToLowerInvariant).ToArray());
    public string Key => Normalize(Vendor) + ":" + Normalize(Product);
    public override string ToString() => $"{Vendor} {Product}".Replace('_', ' ').Trim();
}

public record NetworkSuggestion(string Target, string Evidence, WatchProduct Product);
public record ThreatItem(ThreatEntry Entry, string Priority, string PriorityReason, string[] Reasons, string Product, bool Watched,
    List<InstalledApp> Devices, ThreatPreference? Acknowledged)
{
    public string Id => Entry.Id;
    public bool HasProduct => Entry.Kev != null || Entry.Products.Length > 0;
    public bool Relevant => Priority == "Urgent" || Watched || Devices.Count > 0;

    public bool InView(bool relevantOnly, DateOnly start, bool includeOlderUrgent) =>
        (!relevantOnly || Relevant) &&
        (includeOlderUrgent && Priority == "Urgent" || Entry.Activity >= start ||
         Entry.UrgentSince is { } urgent && urgent != DateTime.UnixEpoch && DateOnly.FromDateTime(urgent) >= start);
    public double? Probability => Entry.History.LastOrDefault()?.Probability;
    public bool InDigest(DateTime since) => Acknowledged == null && Rank <= 1 &&
        (Entry.Activity >= DateOnly.FromDateTime(since).AddDays(1) || Entry.SignalUtc > since || Entry.UrgentSince > since);
    public bool AlertDue(DateTime? since, DateTime until) => Acknowledged == null && Priority == "Urgent" &&
        Entry.UrgentSince > since && Entry.UrgentSince <= until;
    public int Rank => Priority switch { "Urgent" => 0, "High" => 1, "Elevated" => 2, _ => 3 };
}
public sealed class ThreatBoard
{
    public bool Enabled, Admin, CanViewDevices, NewsEnabled;
    public List<NewsItem> News = [];
    public NewsOptions Options = NewsOptions.Initial;
    public string[] Failed = [];
    public Dictionary<string, DateTime> LastSuccess = [];
    public DateTime? Updated, Evaluated;
    public List<ThreatItem> Threats = [];
    public List<ThreatPreference> Watches = [];
    public List<WatchProduct> Inventory = [];
    public List<NetworkSuggestion> Suggestions = [];
}

public sealed class ThreatIntelligenceService(ICloneDeployDbFactory factory, AuthenticationStateProvider auth,
    IAuthorizationService authorization, TimeProvider clock)
{
    private async Task<bool> Allowed(string policy)
    {
        var user = (await auth.GetAuthenticationStateAsync()).User;
        return user.Identity?.IsAuthenticated == true && (await authorization.AuthorizeAsync(user, policy)).Succeeded;
    }

    public async Task<ThreatBoard> LoadAsync(bool suggestions = false, CancellationToken ct = default)
    {
        if (!await Allowed(Constants.Permissions.ReportSoftware)) throw new UnauthorizedAccessException();
        await using var db = await factory.CreateContextAsync();
        var board = await ProjectAsync(db, await ThreatSnapshot.ReadAsync(db, ct), clock.GetUtcNow().UtcDateTime, ct);
        board.Admin = await Allowed(Constants.Permissions.AdminOnly);
        board.CanViewDevices = await Allowed(Constants.Permissions.DeviceView);
        if (suggestions && board.Admin && await Allowed(Constants.Permissions.MonitoringView))
        {
            var targets = await (from state in db.Set<NetworkCheckState>()
                join target in db.Set<NetworkTarget>() on state.TargetId equals target.Id
                join monitor in db.Set<MonitorDefinition>() on state.MonitorId equals monitor.Id
                where target.Enabled && !target.IsService && state.SnmpSystemJson != null &&
                      state.TargetRevision == target.CheckRevision && state.MonitorRevision == monitor.Revision
                select new { target.Name, state.SnmpSystemJson }).ToListAsync(ct);
            foreach (var target in targets)
            {
                SnmpSystemInfo? system;
                try { system = JsonSerializer.Deserialize<SnmpSystemInfo>(target.SnmpSystemJson!); }
                catch (JsonException) { continue; }
                if (system != null && Suggest(system.Description, system.ObjectId) is { } product &&
                    !board.Watches.Any(w => w.Id == "watch:" + product.Key))
                    board.Suggestions.Add(new(target.Name, system.Description ?? system.ObjectId ?? "", product));
            }
            board.Suggestions = board.Suggestions.Distinct().ToList();
        }
        return board;
    }

    public static WatchProduct? Suggest(string? description, string? objectId)
    {
        var text = WatchProduct.Normalize(description ?? "");
        var oid = (objectId ?? "").TrimStart('.') + ".";
        if (text.Contains("fortigate") || text.Contains("fortios")) return new("Fortinet", "FortiOS");
        if (text.Contains("cisco") && text.Contains("iosxe")) return new("Cisco", "IOS XE");
        if (text.Contains("cisco") && text.Contains("nxos")) return new("Cisco", "NX-OS");
        if (text.Contains("panos")) return new("Palo Alto Networks", "PAN-OS");
        if (text.Contains("vmware") && text.Contains("esxi")) return new("VMware", "ESXi");
        if (text.Contains("synology") && text.Contains("dsm")) return new("Synology", "DSM");
        if (text.Contains("junos")) return new("Juniper Networks", "Junos OS");
        if (oid.StartsWith("1.3.6.1.4.1.9.")) return new("Cisco", "");
        if (oid.StartsWith("1.3.6.1.4.1.12356.")) return new("Fortinet", "");
        if (oid.StartsWith("1.3.6.1.4.1.6574.")) return new("Synology", "");
        return null;
    }

    public async Task<WatchCatalog> GetWatchCatalogAsync(ThreatBoard board, CancellationToken ct = default)
    {
        if (!await Allowed(Constants.Permissions.ReportSoftware) || !await Allowed(Constants.Permissions.AdminOnly))
            throw new UnauthorizedAccessException();
        await using var db = await factory.CreateContextAsync();
        var catalog = await AdvisorySource.ProductsAsync(db, ct);
        // Prefer CISA display names when multiple sources describe the same normalized vendor/product.
        var kev = board.Threats.Select(t => t.Entry.Kev).OfType<ExploitedCve>()
            .Select(k => new WatchProduct(k.VendorProject, k.Product));
        return new WatchCatalog(kev.Concat(Products(board.Threats.SelectMany(t => t.Entry.Products)))
            .Concat(board.Inventory).Concat(Products(catalog)));
    }

    public async Task WatchAsync(string vendor, string product, bool add)
    {
        var watch = new WatchProduct(vendor.Trim(), product.Trim());
        if (watch.Key.StartsWith(':') || watch.Vendor.Length > 100 || watch.Product.Length > 150 ||
            watch.Product.Length > 0 && watch.Key.EndsWith(':')) throw new ArgumentException("Enter a valid vendor and optional product.");
        await Change("watch:" + watch.Key, watch, add);
    }

    public Task AcknowledgeAsync(string cve, bool value) => Change("ack:" + cve, null, value);

    public async Task<ThreatBoard> HeadlinesAsync()
    {
        if (!await Allowed(Constants.Permissions.ReportSoftware)) throw new UnauthorizedAccessException();
        await using var db = await factory.CreateContextAsync();
        var prefs = await db.ThreatPreferences.AsNoTracking().ToDictionaryAsync(x => x.Id);
        var board = new ThreatBoard { Watches = prefs.Values.Where(x => x.Id.StartsWith("watch:")).ToList() };
        await NewsSnapshot.PopulateAsync(db, board, prefs, null,
            clock.GetUtcNow().UtcDateTime, default);
        return board;
    }

    public Task AcknowledgeNewsAsync(string story, bool value) => Change("news:" + story, null, value);

    public async Task SetNewsAsync(NewsOptions options)
    {
        if (!await Allowed(Constants.Permissions.AdminOnly) || !await Allowed(Constants.Permissions.ReportSoftware))
            throw new UnauthorizedAccessException();
        if (options.Days is < 7 or > 90 || options.Sources.Any(name => !NewsOptions.Catalog.Any(s => s.Name == name)))
            throw new ArgumentException("Invalid security news settings.");
        await using var db = await factory.CreateContextAsync();
        var row = await db.AdvisoryFeeds.FindAsync(NewsSnapshot.Settings);
        if (row == null) db.AdvisoryFeeds.Add(row = new() { Id = NewsSnapshot.Settings });
        row.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
        row.Data = JsonSerializer.SerializeToUtf8Bytes(options);
        await db.SaveChangesAsync();
    }

    private async Task Change(string id, WatchProduct? watch, bool add)
    {
        if (!await Allowed(Constants.Permissions.AdminOnly) || !await Allowed(Constants.Permissions.ReportSoftware))
            throw new UnauthorizedAccessException();
        await using var db = await factory.CreateContextAsync();
        if (!add) { await db.ThreatPreferences.Where(x => x.Id == id).ExecuteDeleteAsync(); return; }
        if (watch == null && (id.StartsWith("news:")
            ? !(await NewsSnapshot.ReadAsync(db, default)).Stories.Any(s => "news:" + s.Id == id)
            : (await ThreatSnapshot.ReadAsync(db, default))?.Entries.Any(x => "ack:" + x.Id == id) != true))
            throw new ArgumentException("Threat no longer tracked.");
        if (await db.ThreatPreferences.AnyAsync(x => x.Id == id)) return;
        db.ThreatPreferences.Add(new() { Id = id, Vendor = watch?.Vendor ?? "", Product = watch?.Product ?? "",
            ChangedUtc = clock.GetUtcNow().UtcDateTime, ChangedBy = (await auth.GetAuthenticationStateAsync()).User.Identity?.Name ?? "Administrator" });
        await db.SaveChangesAsync();
    }

    private static IEnumerable<WatchProduct> Products(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var parts = name.Split(':', 2);
            if (parts.Length == 2) yield return new(parts[0], parts[1]);
        }
    }

    internal static async Task<ThreatBoard> ProjectAsync(CloneDeployDbContext db, ThreatSnapshot? snapshot, DateTime now, CancellationToken ct)
    {
        var prefs = await db.ThreatPreferences.AsNoTracking().ToDictionaryAsync(x => x.Id, ct);
        var board = new ThreatBoard { Updated = snapshot?.Updated,
            Enabled = await db.ScheduledTasks.AnyAsync(x => x.Id == ScheduledTaskType.ThreatIntelligence && x.IsEnabled, ct),
            Watches = prefs.Values.Where(x => x.Id.StartsWith("watch:")).OrderBy(x => x.Vendor).ThenBy(x => x.Product).ToList() };
        var report = await VulnerabilityReport.ReadAsync(db, null, false, now, digest: true);
        board.Evaluated = report.LastRun;
        board.Inventory = Products(report.Rows.Where(x => x.Status is "Matched" or "Mapped" or "Partial")
            .SelectMany(x => x.Product.Split(", ", StringSplitOptions.RemoveEmptyEntries))).DistinctBy(x => x.Key).OrderBy(x => x.Key).ToList();
        var followed = board.Inventory.Select(x => x.Key).ToHashSet();
        var devices = report.DetectedRows.SelectMany(row => row.Findings.Where(x => x.HighConfidence)
            .Select(f => (f.Id, row.Devices))).ToLookup(x => x.Id, x => x.Devices);
        await NewsSnapshot.PopulateAsync(db, board, prefs, devices, now, ct);
        if (snapshot == null) return board;
        var week = DateOnly.FromDateTime(now).AddDays(-6);
        foreach (var entry in snapshot.Entries)
        {
            var kev = entry.Kev;
            var products = Products(entry.Products).ToList();
            if (kev != null) products.Insert(0, new(kev.VendorProject, kev.Product));
            var matched = devices[entry.Id].SelectMany(x => x).DistinctBy(x => x.DeviceId).OrderBy(x => x.DeviceName).ToList();
            var manual = products.Any(p => prefs.ContainsKey("watch:" + p.Key) ||
                prefs.ContainsKey("watch:" + WatchProduct.Normalize(p.Vendor) + ":"));
            var automatic = products.Any(p => followed.Contains(p.Key));
            var watched = manual || automatic;
            List<string> why = [];
            if (kev != null) why.Add("CISA KEV");
            if (entry.RansomwareSince != null) why.Add("Ransomware use");
            if (entry.Score >= 9) why.Add("Critical CVSS");
            if (entry.RisingOn >= week) why.Add($"EPSS +{entry.Increase * 100:0.#} pp");
            if (manual) why.Add("Watchlist");
            if (automatic) why.Add("Inventory product");
            if (matched.Count > 0) why.Add("Device match");
            var recentWatch = manual && (kev?.DateAdded >= week || entry.RansomwareSince >= week);
            var (priority, reason) = entry switch
            {
                _ when kev != null && matched.Count > 0 => ("Urgent", "CISA lists this CVE as exploited and it matches a managed device."),
                _ when kev != null && recentWatch => ("Urgent", "A manually watched product has a new KEV listing or ransomware flag in the last seven days."),
                _ when kev != null => ("High", "CISA lists this CVE as exploited."),
                { Score: >= 9 } when watched || matched.Count > 0 => ("High", "Critical severity and a watched product or managed device match."),
                { Score: >= 9 } => ("Elevated", "Critical severity with no watched product or managed device match."),
                _ when entry.RisingOn >= week => ("Elevated", "EPSS rose by at least 10 percentage points in one day during the last week."),
                _ when entry.History.LastOrDefault()?.Probability >= .5 => ("Elevated", "The latest EPSS estimate is at least 50%."),
                _ => ("Informational", "This advisory has no known exploitation, severity or probability signal that raises its priority.")
            };
            if (entry.History.LastOrDefault()?.Probability >= .5) why.Add("EPSS ≥ 50%");
            if (why.Count == 0) why.Add("Recently published");
            prefs.TryGetValue("ack:" + entry.Id, out var ack);
            board.Threats.Add(new(entry, priority, reason, why.ToArray(), products.FirstOrDefault()?.ToString() ?? "Product unavailable",
                watched, matched, ack));
        }
        board.Threats = board.Threats.OrderBy(x => x.Rank).ThenByDescending(x => x.Devices.Count)
            .ThenByDescending(x => x.Entry.Activity).ThenByDescending(x => x.Probability).ToList();
        return board;
    }
}
