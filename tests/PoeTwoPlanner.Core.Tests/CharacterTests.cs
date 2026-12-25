using System.Buffers.Binary;
using PoeTwoPlanner.Core.Character;
using PoeTwoPlanner.Core.Planning;

namespace PoeTwoPlanner.Core.Tests;

public sealed class CharacterTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    // The PoE2 example from https://www.pathofexile.com/developer/docs/reference ("Passive Skill Tree URLs").
    private const string GggExample = "https://pathofexile2.com/game/passive-skill-tree/AAAABwoAAAXO9AAArTcAAjpP1-wAAjpPNGMAAjpPvEYAAA==";

    private int Warrior => f.Tree.Classes.Single(c => c.Name == "Warrior").Index;

    /// <summary>Builds a version 7 tree link: (hash, weapon set or 0) per node.</summary>
    private static string Link(int classIndex, int ascendancySlot, params (int Hash, int WeaponSet)[] nodes)
    {
        var bytes = new List<byte>();
        var buf = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buf, 7);
        bytes.AddRange(buf);
        bytes.Add((byte)classIndex);
        bytes.Add((byte)ascendancySlot);
        BinaryPrimitives.WriteUInt16BigEndian(buf, (ushort)nodes.Length);
        bytes.AddRange(buf[..2]);
        foreach (var (hash, ws) in nodes)
        {
            BinaryPrimitives.WriteUInt16BigEndian(buf, (ushort)hash);
            BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(2), (ushort)(ws > 0 ? 1 : 0));
            bytes.AddRange(buf);
            if (ws > 0) bytes.Add((byte)ws);
        }
        return Convert.ToBase64String(bytes.ToArray()).Replace('+', '-').Replace('/', '_');
    }

    [Fact]
    public void Decodes_the_official_example_link()
    {
        var c = TreeLinkDecoder.Decode(GggExample, f.Tree);

        Assert.Equal("Monk", f.Tree.Classes[c.ClassIndex].Name);
        Assert.Null(c.AscendancyId);
        Assert.Equal(5, c.Nodes.Count);
        Assert.Contains(f.Skill("shadow_monk_notable2"), c.Nodes);
        Assert.Contains(f.Skill("dexterity1"), c.Nodes);
        Assert.Empty(c.UnknownNodes);
    }

    [Fact]
    public void Accepts_a_bare_code_without_padding()
    {
        var code = GggExample.Split('/')[^1].TrimEnd('=');
        Assert.Equal(5, TreeLinkDecoder.Decode(code, f.Tree).Nodes.Count);
    }

    [Fact]
    public void Decodes_ascendancy_slot_and_weapon_sets()
    {
        var link = Link(Warrior, 1, (f.Skill("melee17"), 0), (f.Skill("armour6"), 2), (f.Skill("AscendancyWarrior1Small1"), 0));
        var c = TreeLinkDecoder.Decode(link, f.Tree);

        Assert.Equal("Warrior1", c.AscendancyId);
        Assert.Equal(3, c.Nodes.Count);
        Assert.Equal(2, c.WeaponSets[f.Skill("armour6")]);
        Assert.Single(c.WeaponSets);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a link!!")]
    [InlineData("AAAABg")] // version 6, too short
    [InlineData("AAAACAoAAAA")] // version 8
    [InlineData("AAAABwoAAAXO9A")] // cut off
    public void Rejects_bad_links(string input) =>
        Assert.Throws<CharacterImportException>(() => TreeLinkDecoder.Decode(input, f.Tree));

    [Fact]
    public void Reads_character_json_from_the_api()
    {
        var json = "{\"character\": {\"name\": \"Tester\", \"class\": \"Titan\", \"level\": 40, \"passives\": {"
                   + $"\"hashes\": [{f.Skill("melee17")}, {f.Skill("AscendancyWarrior1Small1")}, 99999], "
                   + $"\"specialisations\": {{\"set1\": [{f.Skill("armour6")}], \"set2\": []}}"
                   + "}}}";
        var c = CharacterInput.Parse(json, f.Tree);

        Assert.Equal(Warrior, c.ClassIndex);
        Assert.Equal("Warrior1", c.AscendancyId);
        Assert.Equal(3, c.Nodes.Count);
        Assert.Equal(1, c.WeaponSets[f.Skill("armour6")]);
        Assert.Equal([99999], c.UnknownNodes);
        Assert.Equal("character JSON: Tester", c.Source);
    }

    [Fact]
    public void Rejects_json_without_passives() =>
        Assert.Throws<CharacterImportException>(() => CharacterInput.Parse("""{"character": {"class": "Warrior"}}""", f.Tree));

    [Fact]
    public void Compares_plan_with_character()
    {
        // Plan: start -> melee17 -> strength3, plus armour6 in weapon set 1.
        var plan = new Allocation(f.Tree, Warrior, "Warrior1");
        plan.Toggle(f.Skill("strength3"));
        plan.Toggle(f.Skill("armour6"));
        var planSets = new Dictionary<int, int> { [f.Skill("armour6")] = 1 };

        // Character: melee17 and armour6 (weapon set 2), plus melee18 which the plan doesn't have.
        var link = Link(Warrior, 1, (f.Skill("melee17"), 0), (f.Skill("armour6"), 2), (f.Skill("melee18"), 0));
        var cmp = PlanComparison.Compare(plan, TreeLinkDecoder.Decode(link, f.Tree), planSets);

        Assert.True(cmp.ClassMatches);
        Assert.True(cmp.AscendancyMatches);
        Assert.Equal([f.Skill("strength3")], cmp.Missing);
        Assert.Equal([f.Skill("melee18")], cmp.Extra);
        Assert.Equal(2, cmp.Shared.Count);
        Assert.Equal([f.Skill("armour6")], cmp.WeaponSetDiffers);
        Assert.False(cmp.IsInSync);
    }

    [Fact]
    public void Next_steps_are_each_adjacent_to_something_taken()
    {
        var plan = new Allocation(f.Tree, Warrior);
        var far = f.Tree.Nodes.Where(n => !n.IsAscendancy && plan.PathTo(n.Skill).Count is > 8 and < 15).First();
        plan.Toggle(far.Skill);

        var empty = new CharacterSnapshot(Warrior, null, new HashSet<int>(), new Dictionary<int, int>(), "test", []);
        var cmp = PlanComparison.Compare(plan, empty, new Dictionary<int, int>());

        var taken = new HashSet<int> { plan.StartNode };
        foreach (var step in cmp.Missing)
        {
            Assert.Contains(f.Tree[step].Neighbors, taken.Contains);
            taken.Add(step);
        }
        Assert.Equal(plan.MainPoints, cmp.Missing.Count);
    }

    [Fact]
    public void Identical_character_is_in_sync()
    {
        var plan = new Allocation(f.Tree, Warrior, "Warrior1");
        plan.Toggle(f.Skill("strength3"));
        var link = Link(Warrior, 1, plan.Allocated.Select(s => (s, 0)).ToArray());

        var cmp = PlanComparison.Compare(plan, TreeLinkDecoder.Decode(link, f.Tree), new Dictionary<int, int>());
        Assert.True(cmp.IsInSync);
    }
}
