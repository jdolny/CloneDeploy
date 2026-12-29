using System.IO.Compression;
using System.Text.Json;
using System.Xml;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services.Scheduler;

internal record NewsSnapshot(List<NewsStory> Stories, Dictionary<string, DateTime> Success, string[] Failed, DateTime Checked)
{
    internal const string Key = "security-news-v1", Settings = "security-news-options";
    internal static async Task<NewsOptions> OptionsAsync(CloneDeployDbContext db, CancellationToken ct)
    {
        var data = await db.AdvisoryFeeds.Where(x => x.Id == Settings).Select(x => x.Data).SingleOrDefaultAsync(ct);
        return data == null ? NewsOptions.Initial : JsonSerializer.Deserialize<NewsOptions>(data)!;
    }

    internal static async Task<NewsSnapshot> ReadAsync(CloneDeployDbContext db, CancellationToken ct)
    {
        var data = await db.AdvisoryFeeds.Where(x => x.Id == Key).Select(x => x.Data).SingleOrDefaultAsync(ct);
        if (data == null) return new([], [], [], DateTime.UnixEpoch);
        using var gzip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        return (await JsonSerializer.DeserializeAsync<NewsSnapshot>(gzip, cancellationToken: ct))!;
    }

    internal byte[] Pack()
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest)) JsonSerializer.Serialize(gzip, this);
        return buffer.ToArray();
    }

    internal void Trim(NewsOptions options, DateTime now)
    {
        foreach (var s in Stories)
            s.Articles.RemoveAll(a => !options.Sources.Contains(a.Source) || a.Published < now.AddDays(-options.Days));
        Stories.RemoveAll(s => s.Articles.Count == 0);
    }

    internal static async Task PopulateAsync(CloneDeployDbContext db, ThreatBoard board, Dictionary<string, ThreatPreference> prefs,
        ILookup<string, List<InstalledApp>>? devices, DateTime now, CancellationToken ct)
    {
        board.NewsEnabled = await db.ScheduledTasks.AnyAsync(t => t.Id == ScheduledTaskType.SecurityNews && t.IsEnabled, ct);
        board.Options = await OptionsAsync(db, ct);
        var snapshot = await ReadAsync(db, ct);
        snapshot.Trim(board.Options, now);
        board.Failed = snapshot.Failed;
        board.LastSuccess = snapshot.Success;
        foreach (var story in snapshot.Stories)
        {
            var item = SecurityNews.Rank(story, board.Watches, now);
            List<InstalledApp> affected = devices == null ? [] : item.Cves.SelectMany(c => devices[c]).SelectMany(x => x).DistinctBy(d => d.DeviceId).ToList();
            board.News.Add(item with { Devices = affected, Acknowledgement = prefs.GetValueOrDefault("news:" + story.Id) });
        }
    }
}

public sealed class SecurityNewsTask(ICloneDeployDbFactory factory, IHttpClientFactory clients, TimeProvider clock,
    ILogger<SecurityNewsTask>? logger = null) : IScheduledTaskHandler
{
    public ScheduledTaskType Type => ScheduledTaskType.SecurityNews;
    public string Name => "Update security news";
    public string Description => "Collect selected RSS and Atom feeds and group emerging threats. Configure sources in Threat intelligence.";
    public Task<List<int>> GetTargetsAsync(CancellationToken ct) => Task.FromResult<List<int>>([1]);
    public Task<string?> GetTargetNameAsync(int targetId, CancellationToken ct) => Task.FromResult<string?>("Security news");

    public async Task RunAsync(int targetId, CancellationToken ct)
    {
        await using var db = await factory.CreateContextAsync();
        using var client = clients.CreateClient("SecurityNews");
        var now = clock.GetUtcNow().UtcDateTime;
        var options = await NewsSnapshot.OptionsAsync(db, ct);
        var snapshot = await NewsSnapshot.ReadAsync(db, ct);
        snapshot.Trim(options, now);
        var failed = new List<string>();
        List<NewsArticle> incoming = [];
        foreach (var source in NewsOptions.Catalog.Where(x => options.Sources.Contains(x.Name)))
        {
            try
            {
                using var response = await client.GetAsync(source.Url, ct);
                response.EnsureSuccessStatusCode();
                using var stream = await response.Content.ReadAsStreamAsync(ct);
                var articles = SecurityNews.Parse(source.Name, stream, now);
                incoming.AddRange(articles.Where(a => a.Published >= now.AddDays(-options.Days)));
                snapshot.Success[source.Name] = now;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or IOException or
                OperationCanceledException or XmlException or InvalidDataException or UriFormatException)
            {
                failed.Add(source.Name);
                logger?.LogWarning(ex, "Security news unavailable from {Publisher}", source.Name);
            }
        }
        SecurityNews.Merge(snapshot.Stories, incoming);
        var watches = await db.ThreatPreferences.AsNoTracking().Where(x => x.Id.StartsWith("watch:")).ToListAsync(ct);
        foreach (var story in snapshot.Stories)
            if (story.MajorSince == null && story.Articles[0].Published >= now.AddDays(-1) && SecurityNews.Rank(story, watches, now).Major)
                story.MajorSince = now;
        var updated = snapshot with { Checked = now, Failed = failed.ToArray() };
        await new AdvisorySource(client, db, now).StoreAsync(NewsSnapshot.Key, updated.Pack(), ct);
        var ids = updated.Stories.Select(s => "news:" + s.Id).ToArray();
        await db.ThreatPreferences.Where(x => x.Id.StartsWith("news:") && !ids.Contains(x.Id)).ExecuteDeleteAsync(ct);
        if (failed.Count > 0) throw new InvalidOperationException("Retained recent items. Failed feeds — " + string.Join(", ", failed));
    }
}
