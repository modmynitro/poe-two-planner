using PoeTwoPlanner.Core.Build;
using PoeTwoPlanner.Core.Planning;

namespace PoeTwoPlanner.Core.Tests;

public sealed class BuildMapperTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    private ImportResult ImportSample() =>
        BuildMapper.Import(f.Tree, BuildSerializer.Deserialize(Fixtures.Read("sample.build")));

    [Fact]
    public void Import_maps_ascendancy_to_class_and_allocates_passives()
    {
        var r = ImportSample();

        Assert.False(r.ClassGuessed);
        Assert.Equal("Warrior", f.Tree.Classes[r.Allocation.ClassIndex].Name);
        Assert.Equal("Warrior1", r.Allocation.AscendancyId);
        foreach (var id in new[] { "melee17", "strength3", "armour6", "melee18", "AscendancyWarrior1Small1" })
            Assert.True(r.Allocation.IsAllocated(f.Skill(id)), id);
        Assert.Equal(["not_a_real_node"], r.UnknownIds);
        Assert.Empty(r.UnselectableIds);
        Assert.Equal(4, r.Allocation.MainPoints);
        Assert.Equal(1, r.Allocation.AscendancyPoints);
    }

    [Fact]
    public void Export_of_unchanged_import_equals_original()
    {
        var r = ImportSample();
        var exported = BuildMapper.Export(r.Allocation, r.Build);
        Assert.Equal(BuildSerializer.Serialize(r.Build), BuildSerializer.Serialize(exported));
    }

    [Fact]
    public void Export_keeps_entry_details_drops_removed_and_appends_new()
    {
        var r = ImportSample();
        r.Allocation.Toggle(f.Skill("melee18"));      // remove
        r.Allocation.Toggle(f.Skill("AscendancyWarrior1Small5")); // add

        var exported = BuildMapper.Export(r.Allocation, r.Build);
        var ids = exported.Passives!.Select(p => p.Id).ToList();

        Assert.DoesNotContain("melee18", ids);
        Assert.Equal("AscendancyWarrior1Small5", ids[^1]);
        Assert.Contains("not_a_real_node", ids);
        Assert.Equal(1, exported.Passives!.Single(p => p.Id == "armour6").WeaponSet);
        Assert.Equal(2, exported.Skills!.Count);
        Assert.Equal("Sample Titan", exported.Name);
        Assert.Contains("melee18", r.Build.Passives!.Select(p => p.Id)); // original untouched
    }

    [Fact]
    public void Class_is_guessed_without_ascendancy()
    {
        var build = new BuildFile { Name = "x", Passives = [new() { Id = "AscendancyWarrior1Small1" }] };
        var r = BuildMapper.Import(f.Tree, build);
        Assert.True(r.ClassGuessed);
        Assert.Equal("Warrior", f.Tree.Classes[r.Allocation.ClassIndex].Name);

        var witchBuild = new BuildFile { Name = "y", Passives = [] };
        Assert.True(BuildMapper.Import(f.Tree, witchBuild).ClassGuessed);
    }

    [Fact]
    public void Weapon_sets_are_reported()
    {
        var r = ImportSample();
        var sets = BuildMapper.WeaponSets(f.Tree, r.Build);
        Assert.Equal(1, sets[f.Skill("armour6")]);
        Assert.Single(sets);
    }
}
