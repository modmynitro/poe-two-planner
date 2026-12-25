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

    private static PassiveTree Build(RawTree raw)
    {
        // Keep only real, positioned nodes. Nodes without a string id are placeholders, "root" is virtual.
        var nodes = new Dictionary<int, PassiveNode>();
        foreach (var (key, r) in raw.Nodes)
        {
            if (r.Id is null || r.X is null || r.Y is null || !int.TryParse(key, out var skill)) continue;
            nodes[skill] = new PassiveNode
            {
                Skill = skill,
                Id = r.Id,
                Name = r.Name ?? "",
                Icon = r.Icon ?? "",
                Stats = r.Stats ?? [],
                X = r.X.Value,
                Y = r.Y.Value,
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
                edges.Add(new PassiveEdge(pair.Item1, pair.Item2, FindArc(raw, from, to)));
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

        return new PassiveTree(classes, nodes, edges, (raw.MinX, raw.MinY, raw.MaxX, raw.MaxY), unplannable);
    }

    private static ArcCenter? FindArc(RawTree raw, int a, int b)
    {
        foreach (var (from, to) in new[] { (a, b), (b, a) })
        {
            if (!raw.Nodes.TryGetValue(from.ToString(), out var r) || r.Connections is null) continue;
            var c = r.Connections.FirstOrDefault(c => c.To == to.ToString());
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
