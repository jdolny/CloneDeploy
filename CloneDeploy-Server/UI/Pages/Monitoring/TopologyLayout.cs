using CloneDeploy_Server.Backend.Services;

namespace CloneDeploy_Server.UI.Pages.Monitoring;

internal sealed record TopologyLayout(List<TopologyLayout.Card> Cards, List<TopologyLayout.Line> Lines,
    List<MapNode> Standalone, int Width, int Height)
{
    internal sealed record Card(MapNode Node, int X, int Y);
    internal sealed record Line(MapLink Link, string Path);
    internal const int WidthPx = 222, HeightPx = 96;
    private const int StepX = WidthPx + 94, StepY = HeightPx + 22;

    internal static TopologyLayout Build(NetworkMap map, Func<MapNode, bool> matches)
    {
        var incoming = map.Links.ToLookup(e => e.Child);
        var parents = map.Links.ToLookup(e => e.Child, e => e.Parent);
        var children = map.Links.ToLookup(e => e.Parent, e => e.Child);
        // Keep every upstream path to a matching device, including redundant routes.
        var visible = map.Nodes.Where(matches).Select(n => n.Id).ToHashSet();
        var pending = new Stack<int>(visible);
        while (pending.TryPop(out var id))
            foreach (var parent in parents[id])
                if (visible.Add(parent)) pending.Push(parent);

        var cards = new Dictionary<int, Card>();
        var lines = new List<Line>();
        var standalone = new List<MapNode>();
        var nodes = map.Nodes.Where(n => visible.Contains(n.Id)).OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(n => n.Id).ToDictionary(n => n.Id);
        var seen = new HashSet<int>();
        var top = 0;
        var width = 0;
        foreach (var start in nodes.Keys)
        {
            if (!seen.Add(start)) continue;
            var component = new List<int>();
            pending.Push(start);
            while (pending.TryPop(out var item))
            {
                component.Add(item);
                foreach (var next in parents[item].Concat(children[item]))
                    if (nodes.ContainsKey(next) && seen.Add(next)) pending.Push(next);
            }
            if (component.Count == 1) { standalone.Add(nodes[start]); continue; }

            // Longest path ranks keep every parent to the left of its children.
            var degree = component.ToDictionary(i => i, i => parents[i].Count());
            var rank = component.ToDictionary(i => i, _ => 0);
            var queue = new Queue<int>(component.Where(i => degree[i] == 0));
            while (queue.TryDequeue(out var current))
                foreach (var child in children[current].Where(visible.Contains))
                {
                    rank[child] = Math.Max(rank[child], rank[current] + 1);
                    if (--degree[child] == 0) queue.Enqueue(child);
                }
            var columns = component.GroupBy(i => rank[i]).OrderBy(g => g.Key).ToList();
            var rows = columns.Max(g => g.Count());
            foreach (var column in columns)
            {
                var x = 20 + column.Key * StepX;
                var y = top + 32 + (rows - column.Count()) * StepY / 2;
                foreach (var key in column.OrderBy(i => parents[i].Select(p => cards.GetValueOrDefault(p)?.Y ?? 0).DefaultIfEmpty().Average())
                             .ThenBy(i => nodes[i].Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i))
                {
                    cards.Add(key, new(nodes[key], x, y));
                    y += StepY;
                }
                width = Math.Max(width, x + WidthPx + 20);
            }
            foreach (var child in component)
                foreach (var edge in incoming[child])
                {
                    var from = cards[edge.Parent];
                    var to = cards[child];
                    int x = from.X + WidthPx, y = from.Y + HeightPx / 2, end = to.Y + HeightPx / 2;
                    // Bypass intermediate columns via the component's upper gutter.
                    var path = to.X - from.X == StepX
                        ? $"M{x} {y} C{x + 50} {y} {to.X - 50} {end} {to.X} {end}"
                        : $"M{x} {y} h24 V{top + 14} H{to.X - 24} V{end} H{to.X}";
                    lines.Add(new(edge, path));
                }
            top += rows * StepY + 34;
        }
        return new(cards.Values.ToList(), lines, standalone, width, top);
    }
}
