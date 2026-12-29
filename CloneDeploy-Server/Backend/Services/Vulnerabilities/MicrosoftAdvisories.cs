using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record MicrosoftFix(string Cve, string Product, string Kb, string? FixedBuild,
    string[] Replaces, double? Score, DateTime ReleasedUtc);

internal sealed partial class AdvisorySource
{
    private const string MsrcUrl = "https://api.msrc.microsoft.com/cvrf/v3.0/";

    private async Task<JsonDocument> MicrosoftJsonAsync(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, MsrcUrl + path);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
    }

    // Use Microsoft's release index so an unpublished month is never treated as a failed import.
    public async Task<List<MicrosoftFix>> MicrosoftAsync(CancellationToken ct)
    {
        using var index = await MicrosoftJsonAsync("updates", ct);
        var months = index.RootElement.GetProperty("value").EnumerateArray()
            .Where(x => DateTime.TryParseExact(x.GetProperty("ID").GetString(), "yyyy-MMM",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) && month <= now)
            .OrderByDescending(x => x.GetProperty("InitialReleaseDate").GetDateTimeOffset())
            .Take(12).ToArray();
        if (months.Length == 0) throw new InvalidDataException("No MSRC monthly releases.");
        var all = new List<MicrosoftFix>();
        foreach (var month in months)
        {
            var id = month.GetProperty("ID").GetString()!;
            if (!Regex.IsMatch(id, @"^[0-9]{4}-[A-Za-z]{3}$")) throw new InvalidDataException("Invalid MSRC month.");
            var key = "msrc-" + id;
            var revision = month.GetProperty("CurrentReleaseDate").GetDateTimeOffset().UtcDateTime;
            var cached = await db.AdvisoryFeeds.Where(x => x.Id == key && x.UpdatedUtc >= revision)
                .Select(x => x.Data).SingleOrDefaultAsync(ct);
            if (cached != null)
            {
                using var gzip = new GZipStream(new MemoryStream(cached), CompressionMode.Decompress);
                all.AddRange((await JsonSerializer.DeserializeAsync<List<MicrosoftFix>>(gzip, cancellationToken: ct))!);
                continue;
            }
            using var doc = await MicrosoftJsonAsync("cvrf/" + id, ct);
            var fixes = ParseMicrosoft(doc.RootElement);
            if (fixes.Count == 0) throw new InvalidDataException($"No applicable MSRC records in {id}.");
            await StoreAsync(key, Pack(fixes), ct);
            all.AddRange(fixes);
        }
        return all;
    }

    internal static List<MicrosoftFix> ParseMicrosoft(JsonElement root)
    {
        static IEnumerable<JsonElement> Items(JsonElement parent, string key) =>
            parent.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];
        static string? Text(JsonElement parent, string key) =>
            parent.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        var products = root.GetProperty("ProductTree").GetProperty("FullProductName").EnumerateArray()
            .ToDictionary(x => x.GetProperty("ProductID").GetString()!, x => x.GetProperty("Value").GetString()!);
        var initial = root.GetProperty("DocumentTracking").GetProperty("InitialReleaseDate").GetDateTimeOffset().UtcDateTime;
        var result = new List<MicrosoftFix>();
        foreach (var entry in root.GetProperty("Vulnerability").EnumerateArray())
        {
            var cve = Text(entry, "CVE");
            if (cve == null || !Regex.IsMatch(cve, @"^CVE-[0-9]{4}-[0-9]+$")) continue;
            var scores = new Dictionary<string, double>();
            foreach (var set in Items(entry, "CVSSScoreSets"))
                if (set.TryGetProperty("BaseScore", out var score) && score.TryGetDouble(out var number) && number is >= 0 and <= 10)
                    foreach (var product in Items(set, "ProductID")) scores[product.GetString()!] = number;
            var issued = Items(entry, "RevisionHistory").Select(x => x.GetProperty("Date").GetDateTimeOffset().UtcDateTime)
                .Where(x => x.Year > 2000).DefaultIfEmpty(initial).Min();
            foreach (var fix in Items(entry, "Remediations"))
            {
                if (fix.GetProperty("Type").GetInt32() != 2 || !fix.TryGetProperty("Description", out var description)) continue;
                var kb = Text(description, "Value");
                if (kb == null || !Regex.IsMatch(kb, @"^[0-9]{6,8}$")) continue;
                var replaces = Regex.Matches(Text(fix, "Supercedence") ?? "", @"\b[0-9]{6,8}\b").Select(m => m.Value).ToArray();
                foreach (var item in Items(fix, "ProductID"))
                {
                    var id = item.GetString()!;
                    if (!products.TryGetValue(id, out var product) ||
                        !(product.StartsWith("Windows ", StringComparison.Ordinal) ||
                          product.StartsWith("Microsoft .NET Framework ", StringComparison.Ordinal))) continue;
                    result.Add(new(cve, product, kb, Text(fix, "FixedBuild"), replaces,
                        scores.TryGetValue(id, out var score) ? score : null, issued));
                }
            }
        }
        return result;
    }
}
