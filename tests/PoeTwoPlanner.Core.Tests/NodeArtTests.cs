using PoeTwoPlanner.Core.Sprites;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Tests;

public sealed class NodeArtTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    private static SpriteSheet Sheet(string name) => SpriteSheet.Parse(Fixtures.Read(Path.Combine("assets", name)));

    private readonly NodeArt _art = new(Sheet("skills.json"), Sheet("skills-disabled.json"), Sheet("frame.json"));

    [Fact]
    public void Parses_sheet_metadata()
    {
        var sheet = _art.ActiveIcons;
        Assert.Equal("skills.webp", sheet.Image);
        Assert.Equal(0.5, sheet.Scale);
        Assert.True(sheet.Width > 0 && sheet.Height > 0);
        Assert.True(sheet.TryGet("normalActive:Art/2DArt/SkillIcons/passives/2handeddamage.png", out var r));
        Assert.Equal(34, r.W);
    }

    [Fact]
    public void Picks_active_and_inactive_icons_by_node_kind()
    {
        var notable = f.Tree.Nodes.First(n => n.Kind == NodeKind.Notable && !n.IsAscendancy);
        var active = _art.Icon(notable, allocated: true)!.Value;
        var inactive = _art.Icon(notable, allocated: false)!.Value;

        Assert.StartsWith("notableActive:", active.Key);
        Assert.StartsWith("notableInactive:", inactive.Key);
        Assert.Equal(active.Rect.W / 0.5, active.Width);
    }

    [Fact]
    public void Frames_follow_node_kind_and_state()
    {
        var small = f.Tree[f.Skill("melee17")];
        Assert.Equal("frame:PSSkillFrame", _art.Frame(small, false)!.Value.Key);
        Assert.Equal("frame:PSSkillFrameActive", _art.Frame(small, true)!.Value.Key);

        var keystone = f.Tree.Nodes.First(n => n.Kind == NodeKind.Keystone);
        Assert.Equal("frame:KeystoneFrameAllocated", _art.Frame(keystone, true)!.Value.Key);

        var ascNotable = f.Tree.Nodes.First(n => n is { IsAscendancy: true, Kind: NodeKind.Notable, IsMultipleChoice: false });
        Assert.Equal("frame:AscendancyFrameNotableUnallocated", _art.Frame(ascNotable, false)!.Value.Key);

        Assert.Null(_art.Frame(f.Tree[f.Skill("marauder594")], true));
    }

    [Fact]
    public void Nearly_every_drawable_node_gets_an_icon()
    {
        var drawable = f.Tree.Nodes
            .Where(n => !n.IsDetached && n.Kind is NodeKind.Small or NodeKind.Notable or NodeKind.Keystone)
            .ToList();
        var missing = drawable.Count(n => _art.Icon(n, false) is null);
        Assert.True(missing < drawable.Count / 100, $"{missing} of {drawable.Count} nodes have no icon");
    }
}

public sealed class NodeArtFallbackTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    private static SpriteSheet Sheet(string name) => SpriteSheet.Parse(Fixtures.Read(Path.Combine("assets", name)));

    private static readonly SpriteSheet Empty =
        SpriteSheet.Parse("""{"frames": {}, "meta": {"image": "x.webp", "scale": "0.5", "size": {"w": 1, "h": 1}}}""");

    [Fact]
    public void Jewel_sockets_get_a_jewel_frame_and_no_icon()
    {
        var art = new NodeArt(Sheet("skills.json"), Sheet("skills-disabled.json"), Sheet("frame.json"));
        var jewel = f.Tree.Nodes.First(n => n.Kind == NodeKind.JewelSocket && !n.IsDetached);

        Assert.Null(art.Icon(jewel, true));
        Assert.Equal("frame:JewelFrameAllocated", art.Frame(jewel, true)!.Value.Key);
    }

    [Fact]
    public void Multiple_choice_ascendancy_nodes_get_the_multichoice_frame()
    {
        var art = new NodeArt(Sheet("skills.json"), Sheet("skills-disabled.json"), Sheet("frame.json"));
        var choice = f.Tree.Nodes.First(n => n is { IsAscendancy: true, IsMultipleChoice: true });

        Assert.Equal("frame:AscendancyFrameMultichoiceUnallocated", art.Frame(choice, false)!.Value.Key);
        Assert.Equal("frame:AscendancyStartNode", art.Frame(f.Tree[f.Skill("AscendancyWarrior1Start")], false)!.Value.Key);
    }

    [Fact]
    public void Missing_sprites_give_no_art()
    {
        var art = new NodeArt(Empty, Empty, Empty);
        var notable = f.Tree.Nodes.First(n => n.Kind == NodeKind.Notable);

        Assert.Null(art.Icon(notable, true));
        Assert.Null(art.Frame(notable, true));
    }
}
