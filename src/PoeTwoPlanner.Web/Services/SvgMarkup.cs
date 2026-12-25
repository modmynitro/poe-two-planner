using System.Globalization;
using System.Text;
using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Web.Services;

/// <summary>
/// Builds the SVG for the whole tree as one markup string. With ~5k elements this is far cheaper than letting
/// Blazor diff individual elements, and it only has to happen when the allocation changes.
/// Output contains only numbers and fixed class names, never data from a .build file.
/// </summary>
public static class SvgMarkup
{
    public static bool IsVisible(PassiveNode node, Allocation allocation) =>
        !node.IsDetached && (!node.IsAscendancy || node.AscendancyId == allocation.AscendancyId);

    public static string Edges(PassiveTree tree, Allocation allocation)
    {
        var sb = new StringBuilder(tree.Edges.Count * 64);
        foreach (var allocatedPass in new[] { false, true })
        {
            foreach (var e in tree.Edges)
            {
                var (a, b) = (tree[e.From], tree[e.To]);
                if (!IsVisible(a, allocation) || !IsVisible(b, allocation)) continue;
                var allocated = allocation.IsAllocated(a.Skill) && allocation.IsAllocated(b.Skill);
                if (allocated != allocatedPass) continue;
                sb.Append("<path class=\"e").Append(allocated ? " a" : "").Append(a.IsAscendancy ? " asc" : "")
                    .Append("\" d=\"").Append(PathData(tree, e)).Append("\"/>");
            }
        }
        return sb.ToString();
    }

    public static string Nodes(PassiveTree tree, Allocation allocation, IReadOnlyDictionary<int, int> weaponSets, string? search)
    {
        var sb = new StringBuilder(tree.Nodes.Count * 96);
        var query = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        foreach (var n in tree.Nodes)
        {
            if (!IsVisible(n, allocation)) continue;
            sb.Append("<circle data-s=\"").Append(n.Skill).Append("\" class=\"n ").Append(KindClass(n));
            if (n.IsAttribute) sb.Append(" attr");
            if (allocation.IsAllocated(n.Skill)) sb.Append(" a");
            if (weaponSets.TryGetValue(n.Skill, out var ws)) sb.Append(" ws").Append(ws);
            if (!allocation.IsSelectable(n.Skill)) sb.Append(" off");
            if (query is not null && Matches(n, query)) sb.Append(" match");
            sb.Append("\" cx=\"").Append(F(n.X)).Append("\" cy=\"").Append(F(n.Y))
                .Append("\" r=\"").Append(F(Radius(n))).Append("\"/>");
        }
        return sb.ToString();
    }

    /// <summary>SVG path data for an edge: an orbit arc when the data gives a centre, else a straight line.</summary>
    public static string PathData(PassiveTree tree, PassiveEdge e)
    {
        var (a, b) = (tree[e.From], tree[e.To]);
        if (e.Arc is not { } c)
            return $"M{F(a.X)} {F(a.Y)}L{F(b.X)} {F(b.Y)}";

        var r = Math.Sqrt((a.X - c.X) * (a.X - c.X) + (a.Y - c.Y) * (a.Y - c.Y));
        // Sweep direction from the sign of the cross product; orbit neighbours are always on the minor arc.
        var cross = (a.X - c.X) * (b.Y - c.Y) - (a.Y - c.Y) * (b.X - c.X);
        var sweep = cross > 0 ? 1 : 0;
        return $"M{F(a.X)} {F(a.Y)}A{F(r)} {F(r)} 0 0 {sweep} {F(b.X)} {F(b.Y)}";
    }

    public static double Radius(PassiveNode n) => n.Kind switch
    {
        NodeKind.ClassStart => 100,
        NodeKind.Keystone => 115,
        NodeKind.AscendancyStart => 90,
        NodeKind.Notable => 80,
        NodeKind.JewelSocket => 75,
        NodeKind.Mastery => 75,
        _ => 50,
    };

    public static bool Matches(PassiveNode n, string query) =>
        n.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || n.Stats.Any(s => s.Contains(query, StringComparison.OrdinalIgnoreCase));

    private static string KindClass(PassiveNode n) => n.Kind switch
    {
        NodeKind.Notable => "notable",
        NodeKind.Keystone => "keystone",
        NodeKind.JewelSocket => "jewel",
        NodeKind.Mastery => "mastery",
        NodeKind.ClassStart => "start",
        NodeKind.AscendancyStart => "ascstart",
        _ => "small",
    };

    public static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
