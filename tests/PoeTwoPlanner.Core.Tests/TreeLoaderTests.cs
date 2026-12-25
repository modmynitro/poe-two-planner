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
}
