using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services.Scheduler;

public sealed record ExploitedCve(string CveID, string VendorProject, string Product, string VulnerabilityName,
    DateOnly DateAdded, string ShortDescription, string RequiredAction, string KnownRansomwareCampaignUse);
public sealed record ExploitedCatalog(List<ExploitedCve> Vulnerabilities);
public sealed record RiskSample(DateOnly Day, double Probability);
public sealed class ThreatEntry
{
    public required string Id { get; init; }
    public string[] Products { get; set; } = [];
    public DateOnly? Published { get; set; }
    public double? Score { get; set; }
    public string? Description { get; set; }
    public string? VendorAdvisory { get; set; }
    public DateTime? SignalUtc { get; set; }
    public ExploitedCve? Kev { get; set; }
    public List<RiskSample> History { get; set; } = [];
    public DateOnly? RisingOn { get; set; }
    public double? Increase { get; set; }
    public DateTime? UrgentSince { get; set; }
    public DateOnly? RansomwareSince { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public DateOnly Activity => new[] { Published, Kev?.DateAdded, RisingOn, RansomwareSince }.Max() ?? DateOnly.MinValue;
}

public sealed record ThreatSnapshot(DateTime Updated, List<ThreatEntry> Entries)
{
    internal const string Key = "threat-intelligence-v1";
    internal static async Task<ThreatSnapshot?> ReadAsync(CloneDeployDbContext db, CancellationToken ct)
    {
        var bytes = await db.AdvisoryFeeds.Where(x => x.Id == Key).Select(x => x.Data).SingleOrDefaultAsync(ct);
        if (bytes == null) return null;
        using var stream = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        return await JsonSerializer.DeserializeAsync<ThreatSnapshot>(stream, cancellationToken: ct)
            ?? throw new InvalidDataException("Invalid threat snapshot.");
    }

    internal byte[] Pack()
    {
        using var output = new MemoryStream();
        using (var stream = new GZipStream(output, CompressionLevel.Fastest)) JsonSerializer.Serialize(stream, this);
        return output.ToArray();
    }
}

public sealed class ThreatIntelligenceTask(ICloneDeployDbFactory factory, IHttpClientFactory clients, TimeProvider clock)
    : IScheduledTaskHandler
{
    public ScheduledTaskType Type => ScheduledTaskType.ThreatIntelligence;
    public string Name => "Update threat intelligence";
    public string Description => "Refresh CISA KEV, recent NVD advisories and daily FIRST EPSS trends without evaluating device inventory.";
    public Task<List<int>> GetTargetsAsync(CancellationToken ct) => Task.FromResult<List<int>>([1]);
    public Task<string?> GetTargetNameAsync(int targetId, CancellationToken ct) => Task.FromResult<string?>("Threat intelligence");

    public async Task RunAsync(int targetId, CancellationToken ct)
    {
        await using var db = await factory.CreateContextAsync();
        using var client = clients.CreateClient("Vulnerabilities");
        var now = clock.GetUtcNow().UtcDateTime;
        // Match the precision of the Postgres alert cursor across successive hourly updates.
        now = now.AddTicks(-(now.Ticks % 10));
        var today = DateOnly.FromDateTime(now);
        var previous = await ThreatSnapshot.ReadAsync(db, ct);
        var entries = previous?.Entries.ToDictionary(x => x.Id) ?? [];
        ThreatEntry Get(string id) => entries.TryGetValue(id, out var existing) ? existing : entries[id] = new() { Id = id };
        var source = new AdvisorySource(client, db, now);
        var catalog = await client.GetFromJsonAsync<ExploitedCatalog>(AdvisorySource.Kev, ct);
        if (catalog?.Vulnerabilities is not { Count: > 0 } ||
            catalog.Vulnerabilities.Any(x => x.DateAdded == default || string.IsNullOrWhiteSpace(x.VendorProject) ||
                string.IsNullOrWhiteSpace(x.Product) || !Regex.IsMatch(x.CveID, @"^CVE-\d{4}-\d{4,}$")))
            throw new InvalidDataException("Incomplete KEV catalog.");
        var exploited = catalog.Vulnerabilities.ToDictionary(x => x.CveID);
        foreach (var item in exploited.Values) Get(item.CveID);
        foreach (var entry in entries.Values)
        {
            var kev = exploited.GetValueOrDefault(entry.Id);
            if (previous != null && kev != null && (entry.Kev == null ||
                kev.KnownRansomwareCampaignUse == "Known" && entry.RansomwareSince == null))
                entry.SignalUtc = now;
            entry.RansomwareSince = kev?.KnownRansomwareCampaignUse == "Known"
                ? entry.RansomwareSince ?? (entry.Kev == null ? kev.DateAdded : today) : null;
            entry.Kev = kev;
        }

        // Track daily changes across the entire EPSS file, including older CVEs outside the NVD window.
        const string baseline = "threat-epss-baseline";
        var daily = previous == null || previous.Updated.Date < now.Date;
        byte[]? current = null;
        var scores = await source.ProbabilityAsync(ct);
        if (daily)
        {
            current = await db.AdvisoryFeeds.Where(x => x.Id == "epss").Select(x => x.Data).SingleAsync(ct);
            if (previous?.Updated.Date == now.Date.AddDays(-1))
            {
                var prior = await db.AdvisoryFeeds.Where(x => x.Id == baseline).Select(x => x.Data).SingleOrDefaultAsync(ct);
                if (prior != null)
                    foreach (var (id, last) in await AdvisorySource.ParseScoresAsync(prior, ct))
                    {
                        if (!scores.TryGetValue(id, out var value) || Math.Round(value - last, 6) < 0.10 ||
                            !Regex.IsMatch(id, @"^CVE-\d{4}-\d{4,}$")) continue;
                        var row = Get(id);
                        row.SignalUtc = now;
                        row.RisingOn = today;
                        row.Increase = value - last;
                        if (row.History.Count == 0) row.History.Add(new(today.AddDays(-1), last));
                    }
            }
        }

        foreach (var advisory in await source.DownloadAsync("modified", ct, intelligence: true))
        {
            if (advisory.Rejected)
            {
                if (!exploited.ContainsKey(advisory.Id)) entries.Remove(advisory.Id);
                continue;
            }
            if (!(advisory.Published >= today.AddDays(-29)) && !entries.ContainsKey(advisory.Id)) continue;
            var row = Get(advisory.Id);
            if (previous != null && advisory.Score >= 9 && !(row.Score >= 9)) row.SignalUtc = now;
            row.Published = advisory.Published;
            row.VendorAdvisory = advisory.VendorAdvisory;
            row.Description = advisory.Description;
            row.Products = advisory.Products;
            row.Score = advisory.Score;
        }
        var snapshot = new ThreatSnapshot(now, entries.Values.Where(x => x.Kev != null || x.Activity >= today.AddDays(-29)).ToList());
        // Reuse previously imported product mappings for older KEVs and rising CVEs.
        foreach (var year in snapshot.Entries.Where(x => (daily || x.RisingOn == today && x.History.Count == 1) && x.Published == null && x.Products.Length == 0)
                     .GroupBy(x => x.Id.Substring(4, 4)))
        {
            var missing = year.ToDictionary(x => x.Id);
            foreach (var record in await AdvisorySource.ReadAsync(db, year.Key, ct))
                if (missing.TryGetValue(record.Id, out var row))
                {
                    row.Published = record.Published;
                    row.Products = record.Rules.Select(x => x.Product).Distinct().ToArray();
                    row.Score = record.Score;
                }
        }
        foreach (var row in snapshot.Entries)
        {
            row.History.RemoveAll(x => x.Day < today.AddDays(-29));
            if (row.History.LastOrDefault()?.Day != today && scores.TryGetValue(row.Id, out var score))
                row.History.Add(new(today, score));
        }
        var board = await ThreatIntelligenceService.ProjectAsync(db, snapshot, now, ct);
        foreach (var threat in board.Threats)
        {
            if (threat.Priority != "Urgent") threat.Entry.UrgentSince = null;
            else if (previous != null) threat.Entry.UrgentSince ??= now;
            else threat.Entry.UrgentSince = DateTime.UnixEpoch; // Silent initial baseline.
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (current != null) await source.StoreAsync(baseline, current, ct);
        await source.StoreAsync(ThreatSnapshot.Key, snapshot.Pack(), ct);
        await tx.CommitAsync(ct);
    }
}
