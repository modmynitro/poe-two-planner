using System.Globalization;
using System.Text.Json;

namespace PoeTwoPlanner.Core.Tree;

public static class TreeLoader
{
    public static async Task<PassiveTree> LoadAsync(Stream json, CancellationToken ct = default)
    {
        var raw = await JsonSerializer.DeserializeAsync(json, RawTreeJsonContext.Default.RawTree, ct)
                  ?? throw new InvalidDataException("Tree data is empty.");
        return Build(raw);
    }

    public static PassiveTree Load(string json)
    {
        var raw = JsonSerializer.Deserialize(json, RawTreeJsonContext.Default.RawTree)
                  ?? throw new InvalidDataException("Tree data is empty.");
        return Build(raw);
    }

    /// <summary>
    /// How far from the tree's centre an ascendancy's nodes may reach once moved there. The class starts sit about
    /// 1,450 units out, so this leaves room for their art.
    /// </summary>
    public const double AscendancyRadius = 1150;

    private static PassiveTree Build(RawTree raw)
    {
        // Keep only real, positioned nodes. Nodes without a string id are placeholders, "root" is virtual.
        static bool Kept(RawNode r, string key) => r.Id is not null && r.X is not null && r.Y is not null && int.TryParse(key, out _);
        var placement = AscendancyPlacement(raw.Nodes.Where(e => Kept(e.Value, e.Key)).Select(e => e.Value));

        var nodes = new Dictionary<int, PassiveNode>();
        foreach (var (key, r) in raw.Nodes)
        {
            if (!Kept(r, key)) continue;
            var skill = int.Parse(key, CultureInfo.InvariantCulture);
            var (x, y) = Place(placement, r.AscendancyId, r.X!.Value, r.Y!.Value);
            nodes[skill] = new PassiveNode
            {
                Skill = skill,
                Id = r.Id!,
                Name = r.Name ?? "",
                Icon = r.Icon ?? "",
                Stats = r.Stats ?? [],
                X = x,
                Y = y,
                Kind = KindOf(r),
                AscendancyId = r.AscendancyId,
                RequiredAscendancyId = r.UnlockConstraint?.Ascendancy,
                UnlockedBy = r.UnlockConstraint?.Nodes ?? [],
                ClassStartIndices = r.ClassStartIndex ?? [],
                IsFree = r.IsFree,
                IsAttribute = r.IsGenericAttribute,
                IsMultipleChoice = r.IsMultipleChoice,
                IsMultipleChoiceOption = r.IsMultipleChoiceOption,
            };
        }

        // Undirected edges from out/in, deduplicated. Edges from a class start to an ascendancy start exist in the
        // data but are neither drawn nor walkable: the ascendancy is its own graph. Mastery links are dropped too.
        var neighbors = nodes.Keys.ToDictionary(k => k, _ => new SortedSet<int>());
        var edges = new List<PassiveEdge>();
        var seen = new HashSet<(int, int)>();
        foreach (var (key, r) in raw.Nodes)
        {
            if (!int.TryParse(key, out var from) || !nodes.TryGetValue(from, out var a)) continue;
            foreach (var toKey in (r.Out ?? []).Concat(r.In ?? []))
            {
                if (!int.TryParse(toKey, out var to) || !nodes.TryGetValue(to, out var b)) continue;
                if (a.AscendancyId != b.AscendancyId) continue;
                // Masteries carry no stats in PoE2: the links only tie the group-centre art to its notables.
                if (a.Kind == NodeKind.Mastery || b.Kind == NodeKind.Mastery) continue;
                var pair = from < to ? (from, to) : (to, from);
                if (!seen.Add(pair)) continue;
                neighbors[from].Add(to);
                neighbors[to].Add(from);
                var arc = FindArc(raw, from, to) is { } c ? Place(placement, a.AscendancyId, c.X, c.Y) : ((double, double)?)null;
                edges.Add(new PassiveEdge(pair.Item1, pair.Item2, arc is var (ax, ay) ? new ArcCenter(ax, ay) : null));
            }
        }

        foreach (var (skill, n) in nodes) n.Neighbors = neighbors[skill].ToArray();

        // An ascendancy is plannable only if the data has its start node; others (e.g. Abyssal Lich, which has no
        // passives of its own in this export) are kept aside so builds and characters still resolve to their class.
        var ascendancyStarts = nodes.Values.Where(n => n.Kind == NodeKind.AscendancyStart)
            .Select(n => n.AscendancyId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var unplannable = new List<Ascendancy>();
        var classes = raw.Classes
            .Select((c, i) =>
            {
                var named = c.Ascendancies
                    .Select((a, slot) => (a, slot: slot + 1))
                    // Ascendancies without a name are placeholders for unreleased content.
                    .Where(x => !string.IsNullOrEmpty(x.a.Name))
                    .Select(x => new Ascendancy(x.a.Id, x.a.Name!, i, x.slot))
                    .ToList();
                unplannable.AddRange(named.Where(a => !ascendancyStarts.Contains(a.Id)));
                return new PassiveClass(i, c.Name, named.Where(a => ascendancyStarts.Contains(a.Id)).ToList());
            })
            .ToList();

        // The data's bounds include the ascendancies' original spots around the edge; measure the tree as drawn.
        var bounds = nodes.Count == 0
            ? (raw.MinX, raw.MinY, raw.MaxX, raw.MaxY)
            : (nodes.Values.Min(n => n.X), nodes.Values.Min(n => n.Y), nodes.Values.Max(n => n.X), nodes.Values.Max(n => n.Y));
        return new PassiveTree(classes, nodes, edges, bounds, unplannable);
    }

    /// <summary>
    /// The data puts every ascendancy in its own spot around the edge of the tree. The game shows the chosen one in
    /// the empty middle instead, so each is moved there: centred on the tree's origin and, if it is too big for the
    /// ring of class starts, scaled down evenly (which keeps its arcs circular).
    /// </summary>
    private static Dictionary<string, (double CenterX, double CenterY, double Scale)> AscendancyPlacement(IEnumerable<RawNode> nodes)
    {
        var placement = new Dictionary<string, (double, double, double)>(StringComparer.Ordinal);
        foreach (var group in nodes.Where(n => n.AscendancyId is not null).GroupBy(n => n.AscendancyId!))
        {
            var (minX, maxX) = (group.Min(n => n.X!.Value), group.Max(n => n.X!.Value));
            var (minY, maxY) = (group.Min(n => n.Y!.Value), group.Max(n => n.Y!.Value));
            var (cx, cy) = ((minX + maxX) / 2, (minY + maxY) / 2);
            var reach = group.Max(n => Math.Sqrt(Math.Pow(n.X!.Value - cx, 2) + Math.Pow(n.Y!.Value - cy, 2)));
            placement[group.Key] = (cx, cy, reach > AscendancyRadius ? AscendancyRadius / reach : 1);
        }
        return placement;
    }

    private static (double X, double Y) Place(
        Dictionary<string, (double CenterX, double CenterY, double Scale)> placement, string? ascendancyId, double x, double y) =>
        ascendancyId is not null && placement.TryGetValue(ascendancyId, out var p)
            ? ((x - p.CenterX) * p.Scale, (y - p.CenterY) * p.Scale)
            : (x, y);

    private static ArcCenter? FindArc(RawTree raw, int a, int b)
    {
        foreach (var (from, to) in new[] { (a, b), (b, a) })
        {
            if (!raw.Nodes.TryGetValue(from.ToString(CultureInfo.InvariantCulture), out var r) || r.Connections is null) continue;
            var c = r.Connections.FirstOrDefault(c => c.To == to.ToString(CultureInfo.InvariantCulture));
            if (c is { Orbit: not 0, OrbitX: { } x, OrbitY: { } y }) return new ArcCenter(x, y);
            if (c is not null) return null;
        }
        return null;
    }

    private static NodeKind KindOf(RawNode r) =>
        r.ClassStartIndex is { Count: > 0 } ? NodeKind.ClassStart
        : r.IsAscendancyStart ? NodeKind.AscendancyStart
        : r.IsKeystone ? NodeKind.Keystone
        : r.IsJewelSocket ? NodeKind.JewelSocket
        : r.IsMastery ? NodeKind.Mastery
        : r.IsNotable ? NodeKind.Notable
        : NodeKind.Small;
}
