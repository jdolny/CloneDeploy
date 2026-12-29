namespace CloneDeploy_Server.Backend.Services;

public sealed class WatchCatalog
{
    private readonly Dictionary<string, string> _vendors = [];
    private readonly Dictionary<string, Dictionary<string, string>> _products = [];

    public WatchCatalog(IEnumerable<WatchProduct> items)
    {
        foreach (var item in items)
        {
            var vendor = ProductChoice.Display(item.Vendor).Trim();
            var product = ProductChoice.Display(item.Product).Trim();
            var vendorKey = WatchProduct.Normalize(vendor);
            var productKey = WatchProduct.Normalize(product);
            if (vendorKey.Length == 0 || vendor.Length > 100) continue;
            _vendors.TryAdd(vendorKey, vendor);
            if (productKey.Length == 0 || product.Length > 150) continue;
            if (!_products.TryGetValue(vendorKey, out var names)) _products[vendorKey] = names = [];
            names.TryAdd(productKey, product);
        }
    }

    public IEnumerable<string> Vendors(string? text) => Search(_vendors, text);
    public IEnumerable<string> Products(string vendor, string? text) =>
        _products.TryGetValue(WatchProduct.Normalize(vendor), out var names) ? Search(names, text) : [];

    private static IEnumerable<string> Search(Dictionary<string, string> names, string? text)
    {
        var query = WatchProduct.Normalize(text ?? "");
        return names.Where(x => x.Key.Contains(query, StringComparison.Ordinal))
            .OrderBy(x => x.Key.StartsWith(query, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => x.Key, StringComparer.Ordinal)
            .Take(20).Select(x => x.Value);
    }
}
