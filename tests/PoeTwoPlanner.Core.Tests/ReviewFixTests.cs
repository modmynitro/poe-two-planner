using PoeTwoPlanner.Core.Build;
using PoeTwoPlanner.Core.Character;
using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Tests;

/// <summary>Regression tests for bugs found in code review.</summary>
public sealed class ReviewFixTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    private int ClassOf(string name) => f.Tree.Classes.Single(c => c.Name == name).Index;

    private static BuildFile Build(string? ascendancy, params string[] passives) => new()
    {
        Name = "x",
        Ascendancy = ascendancy,
        Passives = passives.Select(id => new BuildPassive { Id = id }).ToList(),
    };

    // A main-tree path of the given length from the class start, start excluded.
    private IReadOnlyList<int> PathFromStart(int classIndex, int length)
    {
        var a = new Allocation(f.Tree, classIndex);
        var target = f.Tree.Nodes.First(n => a.PathTo(n.Skill).Count == length && !n.IsAscendancy);
        return a.PathTo(target.Skill);
    }

    private string[] Ids(IEnumerable<int> skills) => skills.Select(s => f.Tree[s].Id).ToArray();

    [Fact]
    public void Abyssal_lich_is_not_offered_but_still_names_the_witch()
    {
        var witch = f.Tree.Classes[ClassOf("Witch")];
        Assert.DoesNotContain(witch.Ascendancies, a => a.Id == "Witch3b");
        Assert.All(f.Tree.Ascendancies.Keys, id => Assert.NotNull(f.Tree.AscendancyStart(id)));
        Assert.Equal(witch.Index, f.Tree.UnplannableAscendancies["Witch3b"].ClassIndex);

        var result = BuildMapper.Import(f.Tree, Build("Witch3b"));
        Assert.Equal(witch.Index, result.Allocation.ClassIndex);
        Assert.Null(result.Allocation.AscendancyId);
        Assert.False(result.ClassGuessed);

        var c = CharacterInput.Parse("""{"character": {"class": "Abyssal Lich", "passives": {"hashes": []}}}""", f.Tree);
        Assert.Equal(witch.Index, c.ClassIndex);
        Assert.Null(c.AscendancyId);
    }

    [Theory]
    [InlineData("Witch3b")]   // known to the game, no passives in this tree
    [InlineData("Witch9")]    // not known at all (newer tree version)
    public void Export_keeps_an_ascendancy_the_tree_cannot_plan(string ascendancy)
    {
        var path = PathFromStart(ClassOf("Witch"), 2);
        var original = Build(ascendancy, Ids(path));
        var result = BuildMapper.Import(f.Tree, original);
        Assert.Equal(ascendancy, BuildMapper.Export(result.Allocation, original).Ascendancy);
    }

    [Fact]
    public void Export_drops_an_unplannable_ascendancy_of_another_class()
    {
        var original = Build("Witch3b");
        var witch = BuildMapper.Import(f.Tree, original).Allocation;
        var warrior = BuildMapper.ChangeClass(witch, ClassOf("Warrior"));
        Assert.Null(BuildMapper.Export(warrior, original).Ascendancy);
    }

    [Fact]
    public void Guessing_the_class_prefers_the_playable_class_of_a_shared_start()
    {
        var warrior = ClassOf("Warrior");
        Assert.Contains(ClassOf("Marauder"), f.Tree.ClassStart(warrior).ClassStartIndices);

        var result = BuildMapper.Import(f.Tree, Build(null, Ids(PathFromStart(warrior, 3))));
        Assert.True(result.ClassGuessed);
        Assert.Equal(warrior, result.Allocation.ClassIndex);
    }

    [Fact]
    public void Picking_the_ascendancy_brings_back_the_build_passives_for_it()
    {
        // No ascendancy named: the class is guessed from the ascendancy node, but the node can't be taken yet.
        var mercAsc = f.Tree.Nodes.First(n => n.AscendancyId == "Mercenary1" && n.Kind != NodeKind.AscendancyStart
                                              && n.Neighbors.Contains(f.Tree.AscendancyStart("Mercenary1")!.Skill));
        var main = PathFromStart(ClassOf("Mercenary"), 3);
        var original = Build(null, [.. Ids(main), mercAsc.Id]);
        var imported = BuildMapper.Import(f.Tree, original);
        Assert.Equal(ClassOf("Mercenary"), imported.Allocation.ClassIndex);
        Assert.Contains(mercAsc.Id, imported.UnselectableIds);

        BuildMapper.SetAscendancy(imported.Allocation, original, "Mercenary1");
        Assert.True(imported.Allocation.IsAllocated(mercAsc.Skill));
        Assert.Equal(1, imported.Allocation.AscendancyPoints);
        Assert.Contains(mercAsc.Id, BuildMapper.Export(imported.Allocation, original).Passives!.Select(p => p.Id));

        // Another ascendancy takes none of them.
        BuildMapper.SetAscendancy(imported.Allocation, original, "Mercenary2");
        Assert.Equal(0, imported.Allocation.AscendancyPoints);
    }

    [Fact]
    public void Changing_class_keeps_allocated_passives_even_with_another_start()
    {
        var warriorPath = PathFromStart(ClassOf("Warrior"), 3);
        var warrior = new Allocation(f.Tree, ClassOf("Warrior"));
        warrior.AllocateUnchecked(warriorPath);

        var witch = BuildMapper.ChangeClass(warrior, ClassOf("Witch"));
        Assert.All(warriorPath, s => Assert.True(witch.IsAllocated(s)));
        Assert.Equal(warriorPath.Count, witch.Disconnected().Count);
    }

    [Fact]
    public void New_paths_always_connect_to_the_start_not_to_an_island()
    {
        var warrior = ClassOf("Warrior");
        var path = PathFromStart(warrior, 6);
        var island = path[4];
        var target = path[5];

        var a = new Allocation(f.Tree, warrior);
        a.AllocateUnchecked([island]);
        Assert.Equal([island], a.Disconnected());

        var taken = a.Toggle(target);
        Assert.Equal(5, taken.Count); // path[0..3] and the target; the island is passed through for free
        Assert.DoesNotContain(island, taken);
        Assert.Empty(a.Disconnected());
    }
}
