using PoeTwoPlanner.Core.Build;
using PoeTwoPlanner.Core.Character;
using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Core.Sprites;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Tests;

/// <summary>Error paths and smaller behaviours that the feature tests don't reach.</summary>
public sealed class ErrorPathTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    private int Warrior => f.Tree.Classes.Single(c => c.Name == "Warrior").Index;

    [Fact]
    public async Task Async_tree_loading_matches_sync_loading()
    {
        await using var stream = File.OpenRead(Fixtures.Path("tree.json"));
        var tree = await TreeLoader.LoadAsync(stream);
        Assert.Equal(f.Tree.Nodes.Count, tree.Nodes.Count);
        Assert.Equal(f.Tree.Edges.Count, tree.Edges.Count);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    public void Empty_tree_data_is_rejected(string json)
    {
        if (json == "null") Assert.Throws<InvalidDataException>(() => TreeLoader.Load(json));
        else Assert.Throws<InvalidOperationException>(() => TreeLoader.Load(json).ClassStart(0));
    }

    [Fact]
    public void Node_lookups_report_missing_nodes()
    {
        Assert.False(f.Tree.TryGet(-1, out _));
        Assert.False(f.Tree.TryGetById("no_such_node", out _));
        Assert.Null(f.Tree.FindEdge(-1, -2));
        Assert.Null(f.Tree.AscendancyStart("NoSuchAscendancy"));
        Assert.Contains("melee17", f.Tree[f.Skill("melee17")].ToString());
    }

    [Fact]
    public void Reset_keeps_only_start_nodes()
    {
        var a = new Allocation(f.Tree, Warrior, "Warrior1");
        a.Toggle(f.Skill("strength3"));
        a.Toggle(f.Skill("AscendancyWarrior1Small1"));
        var version = a.Version;

        a.Reset();

        Assert.Equal(new[] { a.StartNode, a.AscendancyStartNode!.Value }.Order(), a.Allocated.Order());
        Assert.Equal(0, a.MainPoints + a.AscendancyPoints);
        Assert.True(a.Version > version);
    }

    [Fact]
    public void Toggling_another_class_start_changes_nothing()
    {
        var a = new Allocation(f.Tree, Warrior);
        var version = a.Version;
        Assert.Empty(a.Toggle(f.Skill("witch595")));
        Assert.Equal(version, a.Version);
        Assert.False(a.IsSelectable(-1));
    }

    [Fact]
    public void Passive_given_as_number_is_rejected() =>
        Assert.Throws<BuildFormatException>(() => BuildSerializer.Deserialize("""{"name": "x", "passives": [42]}"""));

    [Theory]
    [InlineData("""{"name": "x", "passives": [null, "melee17"]}""")]
    [InlineData("""{"name": "x", "passives": [{"id": null}]}""")]
    [InlineData("""{"name": "x", "passives": [{"weapon_set": 1}]}""")]
    [InlineData("""{"name": "x", "passives": [""]}""")]
    public void Passive_entries_without_an_id_are_rejected(string json)
    {
        var ex = Assert.Throws<BuildFormatException>(() => BuildSerializer.Deserialize(json));
        Assert.Contains("has no id", ex.Message);
    }

    [Fact]
    public void Tree_link_with_unknown_class_is_rejected()
    {
        // version 7, class 200, no ascendancy, 0 nodes
        var code = Convert.ToBase64String([0, 0, 0, 7, 200, 0, 0, 0]);
        var ex = Assert.Throws<CharacterImportException>(() => TreeLinkDecoder.Decode(code, f.Tree));
        Assert.Contains("class 200", ex.Message);
    }

    [Fact]
    public void Tree_link_url_without_code_is_rejected() =>
        Assert.Throws<CharacterImportException>(() => TreeLinkDecoder.Decode("https://pathofexile2.com/", f.Tree));

    [Fact]
    public void Tree_link_keeps_unknown_nodes_apart()
    {
        // version 7, Warrior, 1 node with hash 0xFFFF (not in the tree)
        var code = Convert.ToBase64String([0, 0, 0, 7, (byte)Warrior, 0, 0, 1, 0xFF, 0xFF, 0, 0]);
        var c = TreeLinkDecoder.Decode(code, f.Tree);
        Assert.Empty(c.Nodes);
        Assert.Equal([0xFFFF], c.UnknownNodes);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[1, 2]")]
    [InlineData("""{"character": {"passives": {"hashes": []}}}""")]
    [InlineData("""{"class": "Gardener", "passives": {"hashes": []}}""")]
    public void Bad_character_json_is_rejected(string json) =>
        Assert.Throws<CharacterImportException>(() => CharacterJsonReader.Read(json, f.Tree));

    [Fact]
    public void Character_json_accepts_base_class_and_bare_object()
    {
        var c = CharacterJsonReader.Read("""{"class": "Warrior", "passives": {"hashes": [""" + f.Skill("melee17") + "]}}", f.Tree);
        Assert.Equal(Warrior, c.ClassIndex);
        Assert.Null(c.AscendancyId);
        Assert.Equal("character JSON", c.Source);
    }

    [Fact]
    public void Sprite_sheet_without_meta_is_rejected() =>
        Assert.Throws<InvalidDataException>(() => SpriteSheet.Parse("""{"frames": {}}"""));

    [Fact]
    public async Task Sprite_sheet_parses_async_and_defaults_bad_scale_to_one()
    {
        var json = """{"frames": {"frame:X": {"frame": {"x": 1, "y": 2, "w": 3, "h": 4}}}, "meta": {"image": "a.webp", "scale": "oops", "size": {"w": 10, "h": 20}}}""";
        await using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        var sheet = await SpriteSheet.ParseAsync(stream);

        Assert.Equal(1, sheet.Scale);
        Assert.True(sheet.TryGet("frame:X", out var r));
        Assert.Equal(new SpriteRect(1, 2, 3, 4), r);
    }
}
