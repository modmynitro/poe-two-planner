using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Tests;

public sealed class AllocationTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    private int Warrior => f.Tree.Classes.Single(c => c.Name == "Warrior").Index;

    [Fact]
    public void Starts_with_class_and_ascendancy_start_allocated_for_free()
    {
        var a = new Allocation(f.Tree, Warrior, "Warrior1");
        Assert.True(a.IsAllocated(f.Skill("marauder594")));
        Assert.True(a.IsAllocated(f.Skill("AscendancyWarrior1Start")));
        Assert.Equal(0, a.MainPoints);
        Assert.Equal(0, a.AscendancyPoints);
    }

    [Fact]
    public void Allocating_a_distant_node_takes_the_shortest_connected_path()
    {
        var a = new Allocation(f.Tree, Warrior);
        var target = f.Skill("strength3"); // start -> melee17 -> strength3

        var path = a.PathTo(target);
        Assert.Equal([f.Skill("melee17"), target], path);

        a.Toggle(target);
        Assert.Equal(2, a.MainPoints);
        Assert.Empty(a.Disconnected());
    }

    [Fact]
    public void Paths_are_contiguous_on_long_distances()
    {
        var a = new Allocation(f.Tree, Warrior);
        var far = f.Tree.Nodes.Where(n => !n.IsAscendancy && !n.IsClassStart && !n.IsDetached && a.PathTo(n.Skill).Count > 0)
            .MaxBy(n => Math.Abs(n.X) + Math.Abs(n.Y))!;

        var path = a.PathTo(far.Skill);
        Assert.True(path.Count > 10);
        var previous = a.StartNode;
        foreach (var s in path)
        {
            Assert.Contains(s, f.Tree[previous].Neighbors);
            Assert.False(f.Tree[s].IsClassStart);
            previous = s;
        }
    }

    [Fact]
    public void Deallocating_removes_nodes_that_lose_their_connection()
    {
        var a = new Allocation(f.Tree, Warrior);
        a.Toggle(f.Skill("strength3"));

        var removed = a.Toggle(f.Skill("melee17"));
        Assert.Equal(2, removed.Count);
        Assert.Equal(0, a.MainPoints);
        Assert.True(a.IsAllocated(a.StartNode));
    }

    [Fact]
    public void Start_nodes_cannot_be_removed()
    {
        var a = new Allocation(f.Tree, Warrior, "Warrior1");
        Assert.Empty(a.Toggle(a.StartNode));
        Assert.Empty(a.Toggle(a.AscendancyStartNode!.Value));
    }

    [Fact]
    public void Ascendancy_nodes_path_from_the_ascendancy_start_only()
    {
        var a = new Allocation(f.Tree, Warrior, "Warrior1");
        var asc = f.Skill("AscendancyWarrior1Small1");
        Assert.Equal([asc], a.PathTo(asc));

        var otherAsc = f.Tree.Nodes.First(n => n.AscendancyId == "Warrior2" && n.Kind != NodeKind.AscendancyStart);
        Assert.Empty(a.PathTo(otherAsc.Skill));
        Assert.False(a.IsSelectable(otherAsc.Skill));
    }

    [Fact]
    public void Changing_ascendancy_drops_old_ascendancy_nodes()
    {
        var a = new Allocation(f.Tree, Warrior, "Warrior1");
        a.Toggle(f.Skill("AscendancyWarrior1Small1"));
        a.SetAscendancy("Warrior2");

        Assert.False(a.IsAllocated(f.Skill("AscendancyWarrior1Small1")));
        Assert.True(a.IsAllocated(f.Skill("AscendancyWarrior2Start")));
        Assert.Throws<ArgumentException>(() => a.SetAscendancy("Witch1"));
    }

    [Fact]
    public void Other_class_starts_are_not_walkable()
    {
        var a = new Allocation(f.Tree, Warrior);
        var witchStart = f.Skill("witch595");
        Assert.Empty(a.PathTo(witchStart));
        var full = f.Tree.Nodes.Where(n => !n.IsAscendancy && !n.IsDetached).Select(n => n.Skill)
            .Where(s => a.PathTo(s).Count > 0).SelectMany(a.PathTo);
        Assert.DoesNotContain(full, s => f.Tree[s].IsClassStart);
    }
}
