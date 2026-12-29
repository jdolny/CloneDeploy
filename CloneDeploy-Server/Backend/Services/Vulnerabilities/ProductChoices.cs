using static CloneDeploy_Server.Backend.Services.Scheduler.VulnerabilityTask;

namespace CloneDeploy_Server.Backend.Services;

public record ProductChoice(string Id, string Vendor, string Product, string Reason)
{
    public static string Display(string id) => id.Replace(@"\+", "+").Replace('_', ' ');
    public string DictionaryUrl => "https://services.nvd.nist.gov/rest/json/cpes/2.0?cpeMatchString=" +
        Uri.EscapeDataString($"cpe:2.3:a:{Id}:*:*:*:*:*:*:*:*");
}

public sealed class ProductChoices
{
    public string? Saved { get; }
    public int Devices { get; }
    private readonly string[] _catalog;
    private readonly Dictionary<string, ProductChoice> _suggested = new();

    public ProductChoices(InstalledApp app, string? saved, int devices, string[] catalog, string? evaluated = null)
    {
        Saved = saved;
        Devices = devices;
        _catalog = catalog;
        var name = Normalize(app.MatchingName);
        var clean = app.Platform == "Windows" ? Normalize(SoftwareIdentifier.CleanName(app.MatchingName)) : name;
        var candidates = (evaluated ?? "").Split(", ", StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        foreach (var id in catalog)
        {
            var parts = id.Split(':');
            var product = Normalize(parts[1]);
            var plain = name == product;
            var full = Normalize(parts[0]) + product;
            var cleanup = clean != name && (product == clean || full == clean);
            if (!plain && name != full && !cleanup && id != saved && !candidates.Contains(id)) continue;
            var reason = id == saved ? "Saved mapping" :
                candidates.Contains(id) ? "Candidate from the last evaluation. Check Identification for details." :
                cleanup ? "Product name matches after cleanup. Verify the publisher." :
                string.IsNullOrWhiteSpace(app.Publisher) ? (plain ? "Product name matches. Publisher missing." : "Vendor and product appear in the name.") :
                VendorMatches(id, app.MatchingName, app.Publisher) ? "Product name and publisher match." :
                "Name matches. Check the different publisher.";
            _suggested[id] = Choice(id, reason);
        }
    }

    private static ProductChoice Choice(string id, string reason)
    {
        var parts = id.Split(':');
        return new(id, ProductChoice.Display(parts[0]), ProductChoice.Display(parts[1]), reason);
    }

    public IEnumerable<ProductChoice> Search(string? search)
    {
        var terms = (search ?? "").Replace(@"\+", "+").Split([' ', ':', '_'], StringSplitOptions.RemoveEmptyEntries);
        bool Matches(string id)
        {
            var text = id.Replace(@"\+", "+");
            return terms.All(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        foreach (var choice in _suggested.Values.OrderByDescending(x => x.Id == Saved))
            if (Matches(choice.Id)) yield return choice;
        if (terms.Length == 0) yield break;
        foreach (var id in _catalog)
            if (!_suggested.ContainsKey(id) && Matches(id)) yield return Choice(id, "Search result. Verify the product.");
    }
}
