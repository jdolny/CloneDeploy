using System.IO.Compression;
using System.Text.Json;
using CloneDeploy_Server.Backend.Data;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public record ProductCriterion(string Id, DateOnly? Published, AdvisoryRule Rule);
public record PreviewRange(AdvisoryRule Rule, MatchKind Kind)
{
    public string Result => Kind switch
    {
        MatchKind.Exact or MatchKind.Range => "In range",
        MatchKind.NoMatch => "Outside range or platform",
        MatchKind.Conditional => "Check conditions",
        MatchKind.Unrestricted => "No version limits",
        MatchKind.VersionScheme => "Different version scheme",
        _ => "Cannot compare"
    };
}

public record PreviewCve(string Id, DateOnly? Published, PreviewRange[] Ranges)
{
    public bool Matches => Ranges.Any(x => x.Kind is MatchKind.Exact or MatchKind.Range);
}

public sealed class ProductPreview
{
    public PreviewCve[] Advisories { get; }
    public string ComparisonVersion { get; }
    public int Matches { get; }
    public DateOnly? Latest => Advisories[0].Published;
    public string Example => Advisories[0].Ranges[0].Rule.DescribeVersion();

    public ProductPreview(InstalledApp app, IEnumerable<ProductCriterion> criteria)
    {
        var product = criteria.First().Rule.Product;
        var match = MappingCatalog.Default.Identify(app, new HashSet<string> { product });
        ComparisonVersion = match?.ComparisonVersion ?? app.Version;
        Advisories = criteria.GroupBy(x => x.Id).Select(group => new PreviewCve(group.Key,
            group.First().Published, group.Select(x => x.Rule).Distinct()
                .Select(rule => new PreviewRange(rule, rule.Evaluate(ComparisonVersion, app.Platform)))
                .OrderByDescending(x => x.Kind).ToArray()))
            .OrderByDescending(x => x.Published).ThenByDescending(x => x.Id, StringComparer.Ordinal).ToArray();
        Matches = Advisories.Count(x => x.Matches);
    }
}

// Keep the search list small. Only decompress buckets needed for the visible products.
internal sealed class ProductPreviewIndex
{
    public Dictionary<string, List<ProductCriterion>> Buckets { get; } = new();

    public static string Key(string product)
    {
        uint hash = 2166136261;
        foreach (var c in product) hash = unchecked((hash ^ c) * 16777619);
        return $"product-preview-{hash >> 24:x2}";
    }

    public void Add(Advisory advisory, AdvisoryRule rule)
    {
        var key = Key(rule.Product);
        if (!Buckets.TryGetValue(key, out var bucket)) Buckets[key] = bucket = [];
        bucket.Add(new(advisory.Id, advisory.Published, rule));
    }
}

internal sealed partial class AdvisorySource
{
    public async Task StorePreviewsAsync(ProductPreviewIndex index, CancellationToken ct)
    {
        foreach (var (key, rows) in index.Buckets)
        {
            ct.ThrowIfCancellationRequested();
            await StoreAsync(key, Pack(rows), ct);
        }
    }

    public static async Task<Dictionary<string, ProductPreview>> ReadPreviewsAsync(
        CloneDeployDbContext db, InstalledApp app, string[] products, CancellationToken ct)
    {
        var wanted = products.ToHashSet(StringComparer.Ordinal);
        var keys = wanted.Select(ProductPreviewIndex.Key).Distinct().ToArray();
        var buckets = await db.AdvisoryFeeds.Where(x => keys.Contains(x.Id)).Select(x => x.Data).ToListAsync(ct);
        var result = new Dictionary<string, ProductPreview>();
        foreach (var data in buckets)
        {
            using var gzip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            var rows = await JsonSerializer.DeserializeAsync<List<ProductCriterion>>(gzip, cancellationToken: ct);
            foreach (var group in rows!.Where(x => wanted.Contains(x.Rule.Product)).GroupBy(x => x.Rule.Product))
                result[group.Key] = new(app, group);
        }
        return result;
    }
}
