using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using CloneDeploy_Server.Backend.Data.Models;

namespace CloneDeploy_Server.Backend.Services;

public record NewsSource(string Name, string Url, bool Default = true);
public record NewsOptions(string[] Sources, int Days = 30)
{
    public static readonly NewsSource[] Catalog =
    [
        new("Microsoft Security", "https://www.microsoft.com/en-us/security/blog/feed/"),
        new("Cisco", "https://sec.cloudapps.cisco.com/security/center/psirtrss20/CiscoSecurityAdvisory.xml"),
        new("Fortinet", "https://filestore.fortinet.com/fortiguard/rss/ir.xml"),
        new("UK NCSC", "https://www.ncsc.gov.uk/api/1/services/v1/news-rss-feed.xml"),
        new("Google Threat Intelligence", "https://cloudblog.withgoogle.com/topics/threat-intelligence/rss/"),
        new("Palo Alto Unit 42", "https://unit42.paloaltonetworks.com/feed/"),
        new("CISA", "https://www.cisa.gov/cybersecurity-advisories/all.xml", false),
        new("BleepingComputer", "https://www.bleepingcomputer.com/feed/", false),
        new("The Hacker News", "https://feeds.feedburner.com/TheHackersNews", false),
        new("SANS ISC", "https://isc.sans.edu/rssfeed.xml", false)
    ];
    public static NewsOptions Initial => new(Catalog.Where(s => s.Default).Select(s => s.Name).ToArray());
}

public record NewsArticle(string Source, string Title, string Url, string Summary, DateTime Published, string[] Cves);
public class NewsStory
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public List<NewsArticle> Articles { get; set; } = [];
    public DateTime? MajorSince { get; set; }
}

public record NewsItem(NewsStory Story, int Score, string[] Signals, string[] Watches, string[] Cves,
    List<InstalledApp> Devices, ThreatPreference? Acknowledgement)
{
    public NewsArticle Latest => Story.Articles[0];
    public bool Emerging => Score >= 35;
    public bool Major => Score >= 65;
    public int Sources => Story.Articles.Select(a => a.Source).Distinct().Count();
}

public static class SecurityNews
{
    private static readonly Regex Cve = new(@"\bCVE-\d{4}-\d{4,10}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Tags = new(@"<[^>]*>", RegexOptions.NonBacktracking);
    private static readonly Regex Words = new(@"[\p{L}\p{N}]+");
    private static string Plain(string raw) => Regex.Replace(WebUtility.HtmlDecode(Tags.Replace(raw, " ")), @"\s+", " ").Trim();
    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max] + "…";
    private static bool Safe(string? url, out Uri? uri) =>
        Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 && uri.IsDefaultPort;

    public static List<NewsArticle> Parse(string source, Stream stream, DateTime now)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, MaxCharactersInDocument = 5_000_000 });
        var xml = XDocument.Load(reader);
        if (xml.Root?.Name.LocalName is not ("rss" or "feed" or "RDF")) throw new InvalidDataException("Expected RSS or Atom.");
        List<NewsArticle> result = [];
        foreach (var entry in xml.Descendants().Where(x => x.Name.LocalName is "entry" or "item").Take(250))
        {
            string? Field(string name) => entry.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value;
            var link = entry.Elements().FirstOrDefault(x => x.Name.LocalName == "link" &&
                (string?)x.Attribute("rel") is null or "alternate");
            var url = (string?)link?.Attribute("href") ?? link?.Value.Trim() ?? Field("guid");
            if (!Safe(url, out var uri) || url!.Length > 2048) continue;
            var title = Limit(Plain(Field("title") ?? ""), 300);
            if (title.Length == 0 || !DateTimeOffset.TryParse(Field("pubDate") ?? Field("published") ?? Field("updated") ?? Field("date"),
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) || date.UtcDateTime > now.AddHours(1)) continue;
            var text = Plain(Field("description") ?? Field("summary") ?? Field("content") ?? "");
            var cves = Cve.Matches(title + " " + text).Select(x => x.Value.ToUpperInvariant()).Distinct().Take(40).ToArray();
            var canonical = new UriBuilder(uri!) { Fragment = "" };
            canonical.Query = string.Join("&", uri!.Query.TrimStart('?').Split('&').Where(x => !x.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)));
            result.Add(new(source, title, canonical.Uri.AbsoluteUri, Limit(text, 360), date.UtcDateTime, cves));
        }
        if (result.Count == 0) throw new InvalidDataException("No usable items.");
        return result;
    }

    private static readonly HashSet<string> Common = new("this that with from have after about security vulnerabilities vulnerability attacks attack threat threats exploit exploits exploited actively critical ransomware hackers campaign patch patches warning warns flaw flaws updates update remote code execution zero day microsoft cisco fortinet vmware windows google apple linux chrome android".Split(' '));
    // Distinctive mixed-case names can connect headlines before an identifier exists.
    private static readonly Regex Name = new(@"\b[A-Z][a-z]{2,}[0-9]*[A-Z][a-zA-Z0-9]{3,}\b");
    private static readonly Regex ThreatContext = new(@"\b(?:vulnerability|malware|exploit|flaw|attack|worm|backdoor|bug)\b", RegexOptions.IgnoreCase);
    private static readonly HashSet<string> Products = new(StringComparer.OrdinalIgnoreCase)
        { "SharePoint", "FortiGate", "FortiManager", "FortiClient", "PowerShell", "JavaScript", "OneDrive", "WordPress", "NetScaler", "SonicWall", "WinRAR", "OpenShift", "GitHub", "GitLab", "TikTok", "YouTube" };
    private static HashSet<string> Tokens(string title) => Words.Matches(title.ToLowerInvariant()).Select(x => x.Value)
        .Where(x => x.Length >= 4 && !Common.Contains(x)).ToHashSet();

    public static void Merge(List<NewsStory> stories, IEnumerable<NewsArticle> incoming)
    {
        var urls = stories.SelectMany(s => s.Articles.Select(a => (a.Url, s))).ToDictionary(x => x.Url, x => x.s);
        var tokens = stories.ToDictionary(s => s.Id, s => Tokens(s.Articles[0].Title));
        foreach (var article in incoming.OrderBy(a => a.Published))
        {
            if (urls.TryGetValue(article.Url, out var existing))
            {
                existing.Articles.RemoveAll(x => x.Url == article.Url);
                existing.Articles.Add(article);
                continue;
            }
            var words = Tokens(article.Title);
            bool Related(NewsStory s)
            {
                var anchor = s.Articles[0];
                if (article.Cves.Length == 1 && anchor.Cves.Length == 1)
                    return article.Cves[0] == anchor.Cves[0];
                if (Math.Abs((anchor.Published - article.Published).TotalDays) > 7) return false;
                if (article.Title.Equals(anchor.Title, StringComparison.OrdinalIgnoreCase)) return true;
                if (Name.Matches(article.Title).Any(m => !Products.Contains(m.Value) &&
                    Tokens(anchor.Title).Contains(m.Value.ToLowerInvariant()))) return true;
                var other = tokens[s.Id];
                var shared = words.Count(other.Contains);
                return shared >= 3 && shared * 3 >= 2 * Math.Max(words.Count, other.Count);
            }
            var story = stories.FirstOrDefault(Related);
            if (story == null)
            {
                story = new();
                stories.Add(story);
                tokens.Add(story.Id, words);
            }
            story.Articles.Add(article);
            urls.Add(article.Url, story);
        }
        foreach (var story in stories) story.Articles = story.Articles.OrderByDescending(a => a.Published).ToList();
    }

    private static readonly (string Name, int Points, Regex Pattern)[] Rules =
    [
        Rule("Active exploitation", 40, @"actively exploit(?:ed|ing)|active exploitation|exploited in the wild|under active attack|ongoing attacks"),
        Rule("Zero-day", 35, @"zero[- ]?days?|0[- ]?days?"),
        Rule("Emergency update", 35, @"emergency (?:security )?(?:patch|update)s?|out[- ]of[- ]band"),
        Rule("Unpatched", 35, @"unpatched|no (?:security )?(?:patch|fix|update) (?:is )?(?:available|yet)|patch unavailable"),
        Rule("Ransomware", 25, @"ransomware|extortion campaign"),
        Rule("Remote code execution", 15, @"remote code execution|rce"),
        Rule("Critical", 15, @"critical|wormable")
    ];
    private static (string, int, Regex) Rule(string name, int points, string pattern) =>
        (name, points, new(@"\b(?:" + pattern + @")\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking));

    public static NewsItem Rank(NewsStory story, IEnumerable<ThreatPreference> watches, DateTime now)
    {
        var text = string.Join(" ", story.Articles.Select(a => a.Title + " " + a.Summary));
        var score = 0;
        List<string> signals = [];
        if (story.Articles.Any(a => ThreatContext.IsMatch(a.Title) && Name.Matches(a.Title).Any(m => !Products.Contains(m.Value))))
        {
            signals.Add("Possible named threat");
            score += 35;
        }
        foreach (var rule in Rules)
            if (rule.Pattern.IsMatch(text)) { score += rule.Points; signals.Add(rule.Name); }
        var normalized = " " + string.Join(" ", Words.Matches(text.ToLowerInvariant()).Select(m => m.Value)) + " ";
        bool Mentions(string name)
        {
            var phrase = string.Join(" ", Words.Matches(name.ToLowerInvariant()).Select(m => m.Value));
            return phrase.Length > 1 && normalized.Contains(" " + phrase + " ", StringComparison.Ordinal);
        }
        var matched = watches.Where(w => Mentions(w.Product.Length == 0 ? w.Vendor : w.Product) ||
            story.Articles.Any(a => w.Product.Length == 0 && a.Source.StartsWith(w.Vendor, StringComparison.OrdinalIgnoreCase)))
            .Select(w => $"{w.Vendor} {w.Product}".Trim()).Distinct().ToArray();
        if (story.Articles.Select(a => a.Source).Distinct().Count() > 1) { signals.Add("Multiple sources"); score += 25; }
        if (matched.Length > 0) { signals.Add("Watchlist"); score += 25; }
        if (signals.Any(s => s != "Watchlist") && story.Articles[0].Published >= now.AddDays(-1)) score += 10;
        return new(story, score, signals.ToArray(), matched, story.Articles.SelectMany(a => a.Cves).Distinct().ToArray(), [], null);
    }
}
