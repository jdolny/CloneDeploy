using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal record LinuxRange(string Release, string Source, string Start, string? Fixed);
internal record LinuxAdvisory(string Id, string Modified, List<LinuxRange> Ranges);

internal sealed partial class AdvisorySource
{
    // Keep source-package ranges only. USN/DSA entries would duplicate the per-CVE records.
    internal static LinuxAdvisory ParseLinux(JsonElement doc, string distro, string id, string modified)
    {
        if (doc.GetProperty("id").GetString() != id) throw new InvalidDataException("Unexpected OSV identifier.");
        var result = new LinuxAdvisory(id, modified, []);
        if (doc.TryGetProperty("withdrawn", out _) || !doc.TryGetProperty("affected", out var affected)) return result;
        foreach (var item in affected.EnumerateArray())
        {
            var package = item.GetProperty("package");
            var parts = package.GetProperty("ecosystem").GetString()!.Split(':');
            // Pro/ESM subscriptions are not established by /etc/os-release.
            if (parts.Length < 2 || parts[0] != distro || !char.IsAsciiDigit(parts[1].FirstOrDefault()) ||
                !item.TryGetProperty("ranges", out var ranges)) continue;
            var source = package.GetProperty("name").GetString()!;
            foreach (var range in ranges.EnumerateArray())
            {
                if (range.GetProperty("type").GetString() != "ECOSYSTEM") continue;
                string? start = null;
                foreach (var e in range.GetProperty("events").EnumerateArray())
                {
                    if (e.TryGetProperty("introduced", out var intro)) start = intro.GetString();
                    else
                    {
                        if (start != null && e.TryGetProperty("fixed", out var end))
                            result.Ranges.Add(new(parts[1], source, start, end.GetString()));
                        start = null;
                    }
                }
                if (start != null) result.Ranges.Add(new(parts[1], source, start, null));
            }
        }
        return result;
    }

    internal async Task<List<LinuxAdvisory>> LinuxAsync(string distro, ILogger? logger, CancellationToken ct)
    {
        if (distro is not ("Ubuntu" or "Debian")) throw new ArgumentException(nameof(distro));
        var key = "osv-v1-" + distro;
        var url = "https://osv-vulnerabilities.storage.googleapis.com/" + distro + "/";
        var cached = await db.AdvisoryFeeds.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        List<LinuxAdvisory> prior = [];
        if (cached != null)
        {
            using var gzip = new GZipStream(new MemoryStream(cached.Data), CompressionMode.Decompress);
            prior = (await JsonSerializer.DeserializeAsync<List<LinuxAdvisory>>(gzip, cancellationToken: ct))!;
            if (cached.UpdatedUtc >= now.Date) return prior;
        }
        try
        {
            var pattern = new Regex("^" + distro.ToUpperInvariant() + @"-CVE-[0-9]{4}-[0-9]{4,}$");
            var index = new Dictionary<string, string>();
            foreach (var line in (await client.GetStringAsync(url + "modified_id.csv", ct)).Split('\n', StringSplitOptions.TrimEntries))
            {
                var fields = line.Split(',');
                if (fields.Length == 2 && pattern.IsMatch(fields[1]) &&
                    DateTimeOffset.TryParse(fields[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    index[fields[1]] = fields[0];
            }
            if (index.Count == 0 || index.Count < prior.Count * .9) throw new InvalidDataException("Incomplete OSV index.");
            var records = prior.Where(x => index.GetValueOrDefault(x.Id) == x.Modified).ToDictionary(x => x.Id);
            var changed = index.Keys.Except(records.Keys).ToArray();
            if (prior.Count == 0 || changed.Length > 1000)
            {
                // ZipArchive needs a seekable stream. Avoid buffering a gigabyte in RAM.
                await using var file = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
                    FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromMinutes(30));
                using var response = await client.GetAsync(url + "all.zip", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                response.EnsureSuccessStatusCode();
                await response.Content.CopyToAsync(file, timeout.Token);
                file.Position = 0;
                using var archive = new ZipArchive(file, ZipArchiveMode.Read);
                foreach (var entry in archive.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    var id = Path.GetFileNameWithoutExtension(entry.Name);
                    if (!index.TryGetValue(id, out var modified) || records.ContainsKey(id)) continue;
                    using var stream = entry.Open();
                    using var doc = JsonDocument.Parse(stream);
                    // The index may have advanced since the bulk export was built.
                    var stamp = doc.RootElement.GetProperty("modified").GetString();
                    records[id] = ParseLinux(doc.RootElement, distro, id, stamp == modified ? modified : stamp!);
                }
                if (records.Count < index.Count * .95) throw new InvalidDataException("Incomplete OSV archive.");
            }
            else
            {
                foreach (var id in changed)
                {
                    using var doc = JsonDocument.Parse(await client.GetByteArrayAsync(url + id + ".json", ct));
                    records[id] = ParseLinux(doc.RootElement, distro, id, index[id]);
                }
            }
            var next = records.Values.ToList();
            await StoreAsync(key, Pack(next), ct);
            return next;
        }
        catch (Exception ex) when (prior.Count > 0 && !ct.IsCancellationRequested &&
            ex is HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException)
        {
            logger?.LogWarning(ex, "Using cached {Distribution} security advisories from {Updated}", distro, cached!.UpdatedUtc);
            return prior;
        }
    }
}
