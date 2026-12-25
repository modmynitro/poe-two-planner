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

    [Fact]
    public void Masteries_are_decoration_not_paths()
    {
        var a = new Allocation(f.Tree, Warrior);
        var masteries = f.Tree.Nodes.Where(n => n.Kind == NodeKind.Mastery).ToList();

        Assert.NotEmpty(masteries);
        Assert.All(masteries, m =>
        {
            Assert.Empty(m.Neighbors);
            Assert.False(a.IsSelectable(m.Skill));
            Assert.Empty(a.PathTo(m.Skill));
        });
    }

    [Fact]
    public void Oracle_nodes_need_the_ascendancy_and_their_unlocking_node()
    {
        var druid = f.Tree.Ascendancies["Druid1"].ClassIndex;
        var oracleNode = f.Tree.Nodes.First(n => n.RequiredAscendancyId == "Druid1" && n.UnlockedBy.Count > 0 && n.Kind != NodeKind.Mastery);
        var unlock = oracleNode.UnlockedBy[0];

        Assert.False(new Allocation(f.Tree, druid, "Druid2").IsSelectable(oracleNode.Skill));

        var a = new Allocation(f.Tree, druid, "Druid1");
        Assert.True(a.IsSelectable(oracleNode.Skill));
        Assert.Empty(a.PathTo(oracleNode.Skill)); // locked until the Oracle node is taken

        a.Toggle(unlock);
        Assert.True(a.IsAllocated(unlock));
        var path = a.PathTo(oracleNode.Skill);
        Assert.NotEmpty(path);
        a.Toggle(oracleNode.Skill);

        // Removing the unlocking node drops the Oracle node with it.
        var removed = a.Toggle(unlock);
        Assert.Contains(oracleNode.Skill, removed);
        Assert.False(a.IsAllocated(oracleNode.Skill));
    }

    [Fact]
    public void Switching_away_from_oracle_drops_oracle_only_nodes()
    {
        var druid = f.Tree.Ascendancies["Druid1"].ClassIndex;
        var oracleNode = f.Tree.Nodes.First(n => n.RequiredAscendancyId == "Druid1" && n.UnlockedBy.Count > 0 && n.Kind != NodeKind.Mastery);
        var a = new Allocation(f.Tree, druid, "Druid1");
        a.Toggle(oracleNode.UnlockedBy[0]);
        a.Toggle(oracleNode.Skill);
        Assert.True(a.IsAllocated(oracleNode.Skill));

        a.SetAscendancy("Druid2");
        Assert.False(a.IsAllocated(oracleNode.Skill));
        Assert.Empty(a.Disconnected());
    }
}
