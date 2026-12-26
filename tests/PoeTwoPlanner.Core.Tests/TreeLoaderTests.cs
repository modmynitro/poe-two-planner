using System.Text.Json;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Tests;

public sealed class TreeLoaderTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    [Fact]
    public void Loads_nodes_and_resolves_string_ids()
    {
        Assert.True(f.Tree.Nodes.Count > 5000);
        Assert.True(f.Tree.TryGetById("attributes84", out var attr));
        Assert.Equal(20874, attr.Skill);
        Assert.True(attr.IsAttribute);
    }

    [Fact]
    public void Has_twelve_classes_with_named_ascendancies()
    {
        Assert.Equal(12, f.Tree.Classes.Count);
        var titan = f.Tree.Ascendancies["Warrior1"];
        Assert.Equal("Titan", titan.Name);
        Assert.Equal("Warrior", f.Tree.Classes[titan.ClassIndex].Name);
        Assert.DoesNotContain(f.Tree.Ascendancies.Values, a => string.IsNullOrEmpty(a.Name));
    }

    [Fact]
    public void Warrior_starts_at_the_marauder_node()
    {
        var warrior = f.Tree.Classes.Single(c => c.Name == "Warrior").Index;
        Assert.Equal("marauder594", f.Tree.ClassStart(warrior).Id);
    }

    [Fact]
    public void Edges_never_cross_between_main_tree_and_ascendancy()
    {
        Assert.All(f.Tree.Edges, e => Assert.Equal(f.Tree[e.From].AscendancyId, f.Tree[e.To].AscendancyId));
        Assert.DoesNotContain(f.Skill("AscendancyWarrior1Start"), f.Tree[f.Skill("marauder594")].Neighbors);
    }

    [Fact]
    public void Arc_edges_have_a_centre_equidistant_from_both_ends()
    {
        var arcs = f.Tree.Edges.Where(e => e.Arc is not null).ToList();
        Assert.NotEmpty(arcs);
        Assert.All(arcs, e =>
        {
            var (a, b, c) = (f.Tree[e.From], f.Tree[e.To], e.Arc!.Value);
            var ra = Math.Sqrt(Math.Pow(a.X - c.X, 2) + Math.Pow(a.Y - c.Y, 2));
            var rb = Math.Sqrt(Math.Pow(b.X - c.X, 2) + Math.Pow(b.Y - c.Y, 2));
            Assert.InRange(Math.Abs(ra - rb), 0, 2);
        });
    }

    [Fact]
    public void Each_ascendancy_sits_in_the_middle_inside_the_class_starts()
    {
        foreach (var id in f.Tree.Ascendancies.Keys)
        {
            var nodes = f.Tree.Nodes.Where(n => n.AscendancyId == id).ToList();
            Assert.All(nodes, n => Assert.InRange(Distance(n.X, n.Y, 0, 0), 0, TreeLoader.AscendancyRadius + 0.001));
            Assert.InRange((nodes.Min(n => n.X) + nodes.Max(n => n.X)) / 2, -0.001, 0.001);
            Assert.InRange((nodes.Min(n => n.Y) + nodes.Max(n => n.Y)) / 2, -0.001, 0.001);
        }
        var nearestMainNode = f.Tree.Nodes.Where(n => !n.IsAscendancy).Min(n => Distance(n.X, n.Y, 0, 0));
        Assert.True(nearestMainNode > TreeLoader.AscendancyRadius + 200, $"A main-tree node is {nearestMainNode:0} from the centre.");
    }

    [Fact]
    public void Moving_an_ascendancy_keeps_its_shape_and_scales_only_large_ones()
    {
        var raw = RawPositions();
        // Ranger1 fits as it is; Witch3 is one of the widest and has to shrink.
        foreach (var (id, scaled) in new[] { ("Ranger1", false), ("Witch3", true) })
        {
            var nodes = f.Tree.Nodes.Where(n => n.AscendancyId == id).ToList();
            Assert.True(nodes.Count > 1, id);
            var ratios = nodes.Skip(1).Select(n =>
                Distance(n.X, n.Y, nodes[0].X, nodes[0].Y)
                / Distance(raw[n.Skill].X, raw[n.Skill].Y, raw[nodes[0].Skill].X, raw[nodes[0].Skill].Y)).ToList();
            Assert.All(ratios, r => Assert.InRange(r, ratios[0] - 1e-9, ratios[0] + 1e-9));
            if (scaled) Assert.InRange(ratios[0], 0.5, 0.99);
            else Assert.Equal(1, ratios[0], 9);
        }
    }

    [Fact]
    public void Main_tree_nodes_keep_their_positions_and_the_bounds_fit_the_drawn_tree()
    {
        var raw = RawPositions();
        Assert.All(f.Tree.Nodes.Where(n => !n.IsAscendancy), n => Assert.Equal(raw[n.Skill], (n.X, n.Y)));
        var (minX, minY, maxX, maxY) = f.Tree.Bounds;
        Assert.Equal(f.Tree.Nodes.Min(n => n.X), minX);
        Assert.Equal(f.Tree.Nodes.Min(n => n.Y), minY);
        Assert.Equal(f.Tree.Nodes.Max(n => n.X), maxX);
        Assert.Equal(f.Tree.Nodes.Max(n => n.Y), maxY);
    }

    private static double Distance(double x1, double y1, double x2, double y2) => Math.Sqrt(Math.Pow(x1 - x2, 2) + Math.Pow(y1 - y2, 2));

    /// <summary>Node positions as the data file has them.</summary>
    private static Dictionary<int, (double X, double Y)> RawPositions()
    {
        using var doc = JsonDocument.Parse(Fixtures.Read("tree.json"));
        var positions = new Dictionary<int, (double, double)>();
        foreach (var node in doc.RootElement.GetProperty("nodes").EnumerateObject())
        {
            if (int.TryParse(node.Name, out var skill) && node.Value.TryGetProperty("x", out var x) && node.Value.TryGetProperty("y", out var y))
                positions[skill] = (x.GetDouble(), y.GetDouble());
        }
        return positions;
    }
}
