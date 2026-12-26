using System.Globalization;
using System.Text;
using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Core.Sprites;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Web.Services;

/// <summary>
/// Builds the tree SVG as markup strings, one per layer. With ~5k nodes this is far cheaper than letting Blazor
/// diff individual elements. Layers that depend only on class/ascendancy are rebuilt rarely; the layers that
/// depend on the allocation only contain allocated nodes, so clicking a node stays cheap.
/// Output contains only numbers, fixed class names and sprite keys from GGG's asset files, never .build data.
/// </summary>
public sealed class SvgMarkup(PassiveTree tree, NodeArt? art)
{
    private readonly Dictionary<string, string> _symbolIds = SymbolIds(art);
    private readonly HashSet<string> _roundIcons = RoundIcons(tree, art);

    public PassiveTree Tree { get; } = tree;
    public NodeArt? Art { get; } = art;

    public static bool IsVisible(PassiveNode node, Allocation allocation) =>
        !node.IsDetached
        && (!node.IsAscendancy || node.AscendancyId == allocation.AscendancyId)
        && (node.RequiredAscendancyId is null || node.RequiredAscendancyId == allocation.AscendancyId);

    /// <summary>&lt;symbol&gt; definitions for every sprite, referenced by the node layers with &lt;use&gt;.</summary>
    public string Defs()
    {
        if (Art is null) return "";
        var sb = new StringBuilder(200_000);
        foreach (var sheet in Sheets(Art))
        {
            var href = TreeService.AssetBase + sheet.Image;
            foreach (var (key, r) in sheet.Frames)
            {
                var id = _symbolIds[key];
                // Trim a pixel off each side: when the sheet is scaled, the edge pixels would otherwise blend in a
                // sliver of the neighbouring sprite, which shows as a faint line beside the node.
                var trim = r.W > 4 && r.H > 4 ? 1 : 0;
                sb.Append("<symbol id=\"").Append(id).Append("\" viewBox=\"")
                    .Append(r.X + trim).Append(' ').Append(r.Y + trim).Append(' ')
                    .Append(r.W - 2 * trim).Append(' ').Append(r.H - 2 * trim).Append("\">");
                var round = _roundIcons.Contains(key);
                if (round)
                {
                    // Ascendancy icons are square pictures; the game shows them cut to the round frame.
                    sb.Append("<clipPath id=\"").Append(id).Append("c\"><circle cx=\"").Append(F(r.X + r.W / 2.0))
                        .Append("\" cy=\"").Append(F(r.Y + r.H / 2.0)).Append("\" r=\"").Append(F(Math.Min(r.W, r.H) / 2.0))
                        .Append("\"/></clipPath>");
                }
                sb.Append("<image href=\"").Append(href).Append("\" width=\"").Append(sheet.Width)
                    .Append("\" height=\"").Append(sheet.Height).Append('"');
                if (round) sb.Append(" clip-path=\"url(#").Append(id).Append("c)\"");
                sb.Append("/></symbol>");
            }
        }
        return sb.ToString();
    }

    /// <summary>Every visible edge, unallocated style.</summary>
    public string StaticEdges(Allocation allocation) => Edges(allocation, null, allocatedOnly: false);

    /// <summary>
    /// Edges between two allocated nodes, drawn over the static ones. An edge leading to a weapon-set node takes that
    /// set's colour, so each set's branch can be told apart from the shared tree.
    /// </summary>
    public string AllocatedEdges(Allocation allocation, IReadOnlyDictionary<int, int>? weaponSets = null) =>
        Edges(allocation, weaponSets, allocatedOnly: true);

    /// <summary>Every visible node in its unallocated look.</summary>
    public string StaticNodes(Allocation allocation)
    {
        var sb = new StringBuilder(Tree.Nodes.Count * 160);
        foreach (var n in Tree.Nodes)
            if (IsVisible(n, allocation)) AppendNode(sb, n, allocated: false, selectable: allocation.IsSelectable(n.Skill));
        return sb.ToString();
    }

    /// <summary>Allocated nodes in their allocated look, drawn over the static layer.</summary>
    public string AllocatedNodes(Allocation allocation)
    {
        var sb = new StringBuilder(allocation.Allocated.Count * 200);
        foreach (var s in allocation.Order)
            if (IsVisible(Tree[s], allocation)) AppendNode(sb, Tree[s], allocated: true, selectable: true);
        return sb.ToString();
    }

    /// <summary>Invisible circles on top of everything: the click/hover targets.</summary>
    public string Hits(Allocation allocation)
    {
        var sb = new StringBuilder(Tree.Nodes.Count * 80);
        foreach (var n in Tree.Nodes)
        {
            if (!IsVisible(n, allocation)) continue;
            sb.Append("<circle data-s=\"").Append(n.Skill).Append('"');
            if (!allocation.IsSelectable(n.Skill)) sb.Append(" class=\"off\"");
            sb.Append(" cx=\"").Append(F(n.X)).Append("\" cy=\"").Append(F(n.Y))
                .Append("\" r=\"").Append(F(HitRadius(n))).Append("\"/>");
        }
        return sb.ToString();
    }

    /// <summary>How many upcoming steps get a number on the tree.</summary>
    public const int NumberedSteps = 20;

    /// <summary>Rings for weapon-set nodes, search matches and differences to a character, plus next-step numbers.</summary>
    public string Marks(Allocation allocation, IReadOnlyDictionary<int, int> weaponSets, string? search, PlanComparison? diff)
    {
        var sb = new StringBuilder();
        if (diff is not null)
        {
            foreach (var s in diff.Extra)
                if (IsVisible(Tree[s], allocation)) AppendRing(sb, Tree[s], "extra");
            foreach (var s in diff.Missing)
                if (IsVisible(Tree[s], allocation)) AppendRing(sb, Tree[s], "missing");
            for (var i = 0; i < Math.Min(NumberedSteps, diff.Missing.Count); i++)
            {
                var n = Tree[diff.Missing[i]];
                if (!IsVisible(n, allocation)) continue;
                sb.Append("<text class=\"step\" x=\"").Append(F(n.X)).Append("\" y=\"")
                    .Append(F(n.Y - HitRadius(n) - 30)).Append("\">").Append(i + 1).Append("</text>");
            }
        }

        foreach (var (skill, ws) in weaponSets)
            if (allocation.IsAllocated(skill) && IsVisible(Tree[skill], allocation)) AppendRing(sb, Tree[skill], "ws" + ws);

        var query = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (query is not null)
            foreach (var n in Tree.Nodes)
                if (IsVisible(n, allocation) && Matches(n, query)) AppendRing(sb, n, "match");
        return sb.ToString();
    }

    /// <summary>SVG path data for an edge: an orbit arc when the data gives a centre, else a straight line.</summary>
    public string PathData(PassiveEdge e)
    {
        var (a, b) = (Tree[e.From], Tree[e.To]);
        if (e.Arc is not { } c)
            return $"M{F(a.X)} {F(a.Y)}L{F(b.X)} {F(b.Y)}";

        var r = Math.Sqrt((a.X - c.X) * (a.X - c.X) + (a.Y - c.Y) * (a.Y - c.Y));
        // Sweep direction from the sign of the cross product; orbit neighbours are always on the minor arc.
        var cross = (a.X - c.X) * (b.Y - c.Y) - (a.Y - c.Y) * (b.X - c.X);
        var sweep = cross > 0 ? 1 : 0;
        return $"M{F(a.X)} {F(a.Y)}A{F(r)} {F(r)} 0 0 {sweep} {F(b.X)} {F(b.Y)}";
    }

    /// <summary>Radius of the node's visible art, used for hit targets and highlights.</summary>
    public double HitRadius(PassiveNode n) =>
        Art?.Frame(n, false) is { } frame ? Math.Max(frame.Width, frame.Height) / 2 * 0.85 : Radius(n);

    public static bool Matches(PassiveNode n, string query) =>
        n.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || n.Stats.Any(s => s.Contains(query, StringComparison.OrdinalIgnoreCase));

    public static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    private static IEnumerable<SpriteSheet> Sheets(NodeArt art) => [art.ActiveIcons, art.InactiveIcons, art.Frames];

    /// <summary>Sprite keys of the icons ascendancy nodes use, in either state.</summary>
    private static HashSet<string> RoundIcons(PassiveTree tree, NodeArt? art)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (art is null) return keys;
        foreach (var n in tree.Nodes)
        {
            if (!n.IsAscendancy) continue;
            if (art.Icon(n, false) is { } inactive) keys.Add(inactive.Key);
            if (art.Icon(n, true) is { } active) keys.Add(active.Key);
        }
        return keys;
    }

    private static Dictionary<string, string> SymbolIds(NodeArt? art)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        if (art is null) return ids;
        foreach (var sheet in Sheets(art))
            foreach (var key in sheet.Frames.Keys)
                ids.TryAdd(key, "s" + ids.Count);
        return ids;
    }

    private string Edges(Allocation allocation, IReadOnlyDictionary<int, int>? weaponSets, bool allocatedOnly)
    {
        var sb = new StringBuilder(allocatedOnly ? 4096 : Tree.Edges.Count * 64);
        foreach (var e in Tree.Edges)
        {
            var (a, b) = (Tree[e.From], Tree[e.To]);
            if (!IsVisible(a, allocation) || !IsVisible(b, allocation)) continue;
            var allocated = allocation.IsAllocated(a.Skill) && allocation.IsAllocated(b.Skill);
            if (allocatedOnly && !allocated) continue;
            sb.Append("<path class=\"e").Append(allocatedOnly ? " a" : "").Append(a.IsAscendancy ? " asc" : "");
            if (allocatedOnly && EdgeWeaponSet(weaponSets, a.Skill, b.Skill) is { } ws) sb.Append(" ws").Append(ws);
            sb.Append("\" d=\"").Append(PathData(e)).Append("\"/>");
        }
        return sb.ToString();
    }

    /// <summary>The weapon set of an edge's nodes: the one set either end belongs to, or null if neither or both differ.</summary>
    private static int? EdgeWeaponSet(IReadOnlyDictionary<int, int>? weaponSets, int a, int b)
    {
        if (weaponSets is null) return null;
        int? wa = weaponSets.TryGetValue(a, out var x) ? x : null;
        int? wb = weaponSets.TryGetValue(b, out var y) ? y : null;
        return wa is null ? wb : wb is null || wb == wa ? wa : null;
    }

    private void AppendNode(StringBuilder sb, PassiveNode n, bool allocated, bool selectable)
    {
        var icon = Art?.Icon(n, allocated);
        var frame = Art?.Frame(n, allocated);
        if (icon is null && frame is null)
        {
            // No art for this node (class start, mastery, or sprites unavailable): draw a shape.
            sb.Append("<circle class=\"n ").Append(KindClass(n));
            if (n.IsAttribute) sb.Append(" attr");
            if (allocated) sb.Append(" a");
            if (!selectable) sb.Append(" off");
            sb.Append("\" cx=\"").Append(F(n.X)).Append("\" cy=\"").Append(F(n.Y))
                .Append("\" r=\"").Append(F(Radius(n))).Append("\"/>");
            return;
        }

        if (icon is { } i) AppendUse(sb, i, n);
        if (frame is { } f) AppendUse(sb, f, n);
    }

    private void AppendUse(StringBuilder sb, ArtPiece piece, PassiveNode n)
    {
        if (!_symbolIds.TryGetValue(piece.Key, out var id)) return;
        sb.Append("<use href=\"#").Append(id).Append("\" x=\"").Append(F(n.X - piece.Width / 2))
            .Append("\" y=\"").Append(F(n.Y - piece.Height / 2)).Append("\" width=\"").Append(F(piece.Width))
            .Append("\" height=\"").Append(F(piece.Height)).Append("\"/>");
    }

    private void AppendRing(StringBuilder sb, PassiveNode n, string cls) =>
        sb.Append("<circle class=\"ring ").Append(cls).Append("\" cx=\"").Append(F(n.X)).Append("\" cy=\"")
            .Append(F(n.Y)).Append("\" r=\"").Append(F(HitRadius(n) + 12)).Append("\"/>");

    private static double Radius(PassiveNode n) => n.Kind switch
    {
        NodeKind.ClassStart => 100,
        NodeKind.Keystone => 115,
        NodeKind.AscendancyStart => 90,
        NodeKind.Notable => 80,
        NodeKind.JewelSocket => 75,
        NodeKind.Mastery => 75,
        _ => 50,
    };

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
}
