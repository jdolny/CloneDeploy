using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal sealed partial class AdvisorySource(HttpClient client, CloneDeployDbContext db, DateTime now)
{
    private const string Nvd = "https://nvd.nist.gov/feeds/json/cve/2.0/nvdcve-2.0-";
    internal const string Kev = "https://raw.githubusercontent.com/cisagov/kev-data/main/known_exploited_vulnerabilities.json";
    private const string Epss = "https://epss.empiricalsecurity.com/epss_scores-current.csv.gz";
    private sealed record Batch([property: JsonPropertyName("totalResults")] int Count,
        [property: JsonPropertyName("vulnerabilities")] List<Advisory> Items);
    private static readonly JsonSerializerOptions Options = new() { Converters = { new AdvisoryConverter() } };

    internal static async Task<List<Advisory>> ParseAsync(Stream stream, CancellationToken ct, bool intelligence = false)
    {
        var options = intelligence ? new JsonSerializerOptions { Converters = { new AdvisoryConverter(true) } } : Options;
        var batch = await JsonSerializer.DeserializeAsync<Batch>(stream, options, ct);
        if (batch?.Items is not { Count: > 0 } || batch.Items.Count != batch.Count)
            throw new InvalidDataException("Incomplete NVD feed.");
        return batch.Items;
    }

    internal async Task<List<Advisory>> DownloadAsync(string part, CancellationToken ct, bool intelligence = false)
    {
        using var response = await client.GetAsync(Nvd + part + ".json.gz", ct);
        response.EnsureSuccessStatusCode();
        await using var gzip = new GZipStream(await response.Content.ReadAsStreamAsync(ct), CompressionMode.Decompress);
        return await ParseAsync(gzip, ct, intelligence);
    }

    // Checkpoint each year independently so a failed initial import can resume.
    public async Task RefreshAsync(CancellationToken ct)
    {
        // Earlier compact feeds omitted publication dates. Checkpoint each refreshed year on upgrade.
        const string checkpoint = "modified-with-dates";
        var last = await db.AdvisoryFeeds.Where(x => x.Id == checkpoint).Select(x => (DateTime?)x.UpdatedUtc).SingleOrDefaultAsync(ct);
        var years = await db.AdvisoryFeeds.Select(x => new { x.Id, x.UpdatedUtc }).ToDictionaryAsync(x => x.Id, x => x.UpdatedUtc, ct);
        // The modified window is eight days. Rebuild after a longer interruption.
        var oldest = last >= now.AddDays(-7) ? DateTime.MinValue : now.AddDays(-1);
        for (int year = 2002; year <= now.Year; year++)
        {
            var key = year.ToString(CultureInfo.InvariantCulture);
            if (years.TryGetValue(key, out var updated) && updated.Year >= year && updated >= oldest)
            {
                if (last != null || (await ReadAsync(db, key, ct)).All(x => x.Published != null)) continue;
            }
            var records = await DownloadAsync(key, ct);
            await StoreAsync(key, Pack(records.Where(x => x.Rules.Count > 0)), ct);
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }

        if (last > now.AddHours(-2)) return;
        var changes = await DownloadAsync("modified", ct);
        foreach (var group in changes.GroupBy(x => Math.Max(2002, int.Parse(x.Id.AsSpan(4, 4))).ToString(CultureInfo.InvariantCulture)))
        {
            var records = (await ReadAsync(db, group.Key, ct)).ToDictionary(x => x.Id);
            foreach (var item in group)
            {
                if (item.Rules.Count == 0) records.Remove(item.Id);
                else records[item.Id] = item;
            }
            await StoreAsync(group.Key, Pack(records.Values), ct);
        }
        await StoreAsync(checkpoint, [], ct);
    }

    private static byte[] Pack<T>(IEnumerable<T> records)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest))
            JsonSerializer.Serialize(gzip, records);
        return buffer.ToArray();
    }

    public static async Task<List<Advisory>> ReadAsync(CloneDeployDbContext db, string key, CancellationToken ct)
    {
        var data = await db.AdvisoryFeeds.Where(x => x.Id == key).Select(x => x.Data).SingleOrDefaultAsync(ct);
        if (data == null) return [];
        using var gzip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        return (await JsonSerializer.DeserializeAsync<List<Advisory>>(gzip, cancellationToken: ct))!;
    }

    // A compact product list avoids decompressing every advisory for each mapping dialog.
    private const string CatalogKey = "application-products";
    public Task StoreProductsAsync(IEnumerable<string> products, CancellationToken ct) =>
        StoreAsync(CatalogKey, Pack(products.Order(StringComparer.Ordinal)), ct);

    public static async Task<string[]> ProductsAsync(CloneDeployDbContext db, CancellationToken ct)
    {
        var data = await db.AdvisoryFeeds.Where(x => x.Id == CatalogKey).Select(x => x.Data).SingleOrDefaultAsync(ct);
        if (data != null)
        {
            using var stream = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            return (await JsonSerializer.DeserializeAsync<string[]>(stream, cancellationToken: ct))!;
        }

        // Existing installations can search their downloaded feeds before the first updated task run.
        var products = new HashSet<string>();
        var keys = await db.AdvisoryFeeds.Select(x => x.Id).ToListAsync(ct);
        foreach (var year in keys.Where(x => int.TryParse(x, out _)))
        foreach (var item in await ReadAsync(db, year, ct))
            foreach (var rule in item.Rules) products.Add(rule.Product);
        return products.Order(StringComparer.Ordinal).ToArray();
    }

    internal async Task StoreAsync(string key, byte[] data, CancellationToken ct)
    {
        var row = new AdvisoryFeed { Id = key, Data = data, UpdatedUtc = now };
        if (await db.AdvisoryFeeds.AnyAsync(x => x.Id == key, ct)) db.Update(row);
        else db.Add(row);
        await db.SaveChangesAsync(ct);
        db.Entry(row).State = EntityState.Detached;
    }

    public async Task<HashSet<string>> KnownExploitedAsync(CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await client.GetByteArrayAsync(Kev, ct));
        var ids = doc.RootElement.GetProperty("vulnerabilities").EnumerateArray()
            .Select(x => x.GetProperty("cveID").GetString()!).ToHashSet();
        if (ids.Count == 0) throw new InvalidDataException("Empty KEV feed.");
        return ids;
    }

    public async Task<Dictionary<string, double>> ProbabilityAsync(CancellationToken ct)
    {
        var data = await db.AdvisoryFeeds.Where(x => x.Id == "epss" && x.UpdatedUtc >= now.Date)
            .Select(x => x.Data).SingleOrDefaultAsync(ct);
        var download = data == null;
        data ??= await client.GetByteArrayAsync(Epss, ct);
        var scores = await ParseScoresAsync(data, ct);
        if (download) await StoreAsync("epss", data, ct);
        return scores;
    }

    internal static async Task<Dictionary<string, double>> ParseScoresAsync(byte[] data, CancellationToken ct)
    {
        using var stream = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var reader = new StreamReader(stream);
        var scores = new Dictionary<string, double>();
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (!line.StartsWith("CVE-", StringComparison.Ordinal)) continue;
            var fields = line.Split(',');
            if (fields.Length < 2 || !double.TryParse(fields[1], CultureInfo.InvariantCulture, out var probability) ||
                !double.IsFinite(probability) || probability is < 0 or > 1)
                throw new InvalidDataException("Invalid EPSS score.");
            scores[fields[0]] = probability;
        }
        if (scores.Count == 0) throw new InvalidDataException("Empty EPSS feed.");
        return scores;
    }
}
