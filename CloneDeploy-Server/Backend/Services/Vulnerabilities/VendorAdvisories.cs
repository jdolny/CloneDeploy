using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using static CloneDeploy_Server.Backend.Services.Scheduler.VulnerabilityTask;

namespace CloneDeploy_Server.Backend.Services;

public record VendorRange(string Vendor, string Product, string Start, string End, bool Inclusive)
{
    // Only fill a missing lower bound when the CNA and NVD identify the same
    // product and agree on both the upper version and its inclusivity.
    public static AdvisoryRule Enrich(AdvisoryRule rule, IReadOnlyList<VendorRange> ranges)
    {
        if (rule.Version != "*" || rule.Start != null || rule.End == null || rule.Conditional) return rule;
        var parts = rule.Product.Split(':');
        var product = Normalize(parts[1]);
        var vendor = Normalize(parts[0]);
        var matches = ranges.Where(x => VendorMatches(rule.Product, "", x.Vendor) &&
            (Normalize(x.Product) == product || Normalize(x.Product) == vendor + product)).ToList();
        if (matches.Count != 1 || matches[0].End != rule.End || matches[0].Inclusive != rule.IncludeEnd) return rule;
        return rule with { Start = matches[0].Start, IncludeStart = true, VendorStart = true };
    }

    internal static List<VendorRange> Read(JsonElement record)
    {
        var result = new List<VendorRange>();
        if (!record.TryGetProperty("containers", out var containers) || !containers.TryGetProperty("cna", out var cna)
            || !cna.TryGetProperty("affected", out var affected) || affected.ValueKind != JsonValueKind.Array) return result;
        foreach (var entry in affected.EnumerateArray())
        {
            if (Text(entry, "vendor") is not { } vendor || Text(entry, "product") is not { } product ||
                Text(entry, "defaultStatus") == "affected" || !entry.TryGetProperty("versions", out var versions) ||
                versions.ValueKind != JsonValueKind.Array || versions.GetArrayLength() != 1) continue;
            var range = versions[0];
            var end = Text(range, "lessThan") ?? Text(range, "lessThanOrEqual");
            if (Text(range, "status") != "affected" || range.TryGetProperty("changes", out _) ||
                Text(range, "version") is not { } start || end == null ||
                !AdvisoryRule.Numeric(start) || !AdvisoryRule.Numeric(end) ||
                !start.Any(x => x is >= '1' and <= '9') || AdvisoryRule.Compare(start, end) > 0) continue;
            result.Add(new(vendor, product, start, end, Text(range, "lessThanOrEqual") != null));
        }
        return result;
    }

    private static string? Text(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

internal sealed partial class AdvisorySource
{
    private const string VendorKey = "cve-list-ranges";
    private const string Releases = "https://github.com/CVEProject/cvelistV5/releases/download/";
    private sealed record Snapshot(DateTime Release, Dictionary<string, List<VendorRange>> Ranges);

    public async Task<Dictionary<string, List<VendorRange>>> VendorRangesAsync(ILogger? logger, CancellationToken ct)
    {
        var row = await db.AdvisoryFeeds.AsNoTracking().SingleOrDefaultAsync(x => x.Id == VendorKey, ct);
        Snapshot? cached = null;
        if (row != null)
        {
            using var stream = new GZipStream(new MemoryStream(row.Data), CompressionMode.Decompress);
            cached = await JsonSerializer.DeserializeAsync<Snapshot>(stream, cancellationToken: ct);
            if (cached != null && row.UpdatedUtc > now.AddHours(-2)) return cached.Ranges;
        }

        try
        {
            using var release = JsonDocument.Parse(await client.GetByteArrayAsync(
                "https://api.github.com/repos/CVEProject/cvelistV5/releases/latest", ct));
            var tag = release.RootElement.GetProperty("tag_name").GetString();
            if (tag?.EndsWith("_at_end_of_day", StringComparison.Ordinal) == true)
                tag = tag.Replace("_at_end_of_day", "_2300Z", StringComparison.Ordinal);
            if (!DateTime.TryParseExact(tag, "'cve_'yyyy-MM-dd'_'HHmm'Z'", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var current))
                throw new InvalidDataException("Unrecognized CVE List release.");
            if (cached != null && current <= cached.Release) return cached.Ranges;
            var date = current.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var time = current.ToString("HHmm", CultureInfo.InvariantCulture);
            if (cached == null || current.Date > cached.Release.Date.AddDays(14))
            {
                var initial = new Dictionary<string, List<VendorRange>>();
                await ImportAsync($"{Releases}{tag}/{date}_all_CVEs_at_midnight.zip.zip", initial, true, ct);
                cached = new Snapshot(current.Date, initial);
                // Keep the costly baseline if the small hourly download fails.
                await StoreSnapshotAsync(cached, ct);
            }

            var updated = new Dictionary<string, List<VendorRange>>(cached.Ranges);
            // Hourly releases are cumulative from midnight. Complete previous days first.
            for (var day = cached.Release.Date; day < current.Date; day = day.AddDays(1))
            {
                var d = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                await ImportAsync($"{Releases}cve_{d}_at_end_of_day/{d}_delta_CVEs_at_end_of_day.zip", updated, false, ct);
            }
            await ImportAsync($"{Releases}{tag}/{date}_delta_CVEs_at_{time}Z.zip", updated, false, ct);
            await StoreSnapshotAsync(new Snapshot(current, updated), ct);
            return updated;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or IOException
            or InvalidDataException or JsonException or OperationCanceledException or KeyNotFoundException)
        {
            logger?.LogWarning(ex, "CVE List refresh unavailable. Using the last saved vendor ranges if available.");
            return cached?.Ranges ?? [];
        }
    }

    private async Task StoreSnapshotAsync(Snapshot snapshot, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest))
            JsonSerializer.Serialize(gzip, snapshot);
        await StoreAsync(VendorKey, buffer.ToArray(), ct);
    }

    private async Task ImportAsync(string url, Dictionary<string, List<VendorRange>> ranges, bool full, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(20));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using var file = TemporaryArchive();
        await CopyArchiveAsync(await response.Content.ReadAsStreamAsync(timeout.Token), file, timeout.Token);
        using var outer = new ZipArchive(file, ZipArchiveMode.Read, true);
        if (!full) { ApplyEntries(outer, ranges, ct); return; }

        var nested = outer.GetEntry("cves.zip") ?? throw new InvalidDataException("Missing CVE List archive.");
        await using var inner = TemporaryArchive();
        await using (var content = nested.Open()) await CopyArchiveAsync(content, inner, timeout.Token);
        using var archive = new ZipArchive(inner, ZipArchiveMode.Read);
        ApplyEntries(archive, ranges, ct);
        if (ranges.Count == 0) throw new InvalidDataException("CVE List contained no usable ranges.");
    }

    private static FileStream TemporaryArchive() => new(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);

    private static async Task CopyArchiveAsync(Stream input, FileStream output, CancellationToken ct)
    {
        var buffer = new byte[81920];
        int size;
        while ((size = await input.ReadAsync(buffer, ct)) != 0)
        {
            if (output.Position + size > 2_000_000_000) throw new InvalidDataException("CVE List archive exceeds size limit.");
            await output.WriteAsync(buffer.AsMemory(0, size), ct);
        }
        output.Position = 0;
    }

    private static void ApplyEntries(ZipArchive archive, Dictionary<string, List<VendorRange>> ranges, CancellationToken ct)
    {
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (!Regex.IsMatch(entry.Name, @"^CVE-[0-9]{4}-[0-9]+\.json$")) continue;
            if ((total += entry.Length) > 20_000_000_000) throw new InvalidDataException("CVE List exceeds size limit.");
            var id = entry.Name[..^5];
            ranges.Remove(id);
            if (entry.Length > 16_000_000) continue;
            using var stream = entry.Open();
            using var doc = JsonDocument.Parse(stream);
            var entries = VendorRange.Read(doc.RootElement);
            if (entries.Count != 0) ranges[id] = entries;
        }
    }
}
