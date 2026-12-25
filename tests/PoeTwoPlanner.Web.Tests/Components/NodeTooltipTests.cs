using System.Text.Json;
using Bunit;
using PoeTwoPlanner.Core.Build;
using PoeTwoPlanner.Core.Tree;
using PoeTwoPlanner.Web.Components;

namespace PoeTwoPlanner.Web.Tests.Components;

public sealed class NodeTooltipTests(TreeFixture f) : BunitContext, IClassFixture<TreeFixture>
{
    private PassiveNode Node(Func<PassiveNode, bool> match) => f.Tree.Nodes.First(match);

    private IRenderedComponent<NodeTooltip> Render(PassiveNode node, Action<ComponentParameterCollectionBuilder<NodeTooltip>>? more = null) =>
        Render<NodeTooltip>(p =>
        {
            p.Add(x => x.Node, node);
            more?.Invoke(p);
        });

    [Fact]
    public void Shows_name_kind_and_stats()
    {
        var notable = Node(n => n is { Kind: NodeKind.Notable, IsAscendancy: false } && n.Stats.Count > 1 && n.Name.Length > 0);
        var cut = Render(notable, p => p.Add(x => x.Selectable, true).Add(x => x.Change, 3));

        Assert.Contains(notable.Name, cut.Find(".tooltip-title").TextContent);
        Assert.Equal("Notable", cut.Find(".tooltip-kind").TextContent);
        Assert.Equal(notable.Stats.Count, cut.FindAll(".tooltip-stats li").Count);
        Assert.Contains("notable", cut.Find(".tooltip").ClassName);
        Assert.Equal("Click to allocate 3 points", cut.Find(".tooltip-action").TextContent);
    }

    [Fact]
    public void Floats_next_to_the_mouse()
    {
        var cut = Render(Node(n => n.Kind == NodeKind.Small), p => p.Add(x => x.Hover, new TreeView.NodeHover(1, 100.4, 50)));
        Assert.Equal("left:118px;top:68px", cut.Find(".tooltip").GetAttribute("style"));
    }

    [Theory]
    [InlineData(NodeKind.ClassStart, "Class start")]
    [InlineData(NodeKind.AscendancyStart, "Ascendancy start · Ascendancy")]
    [InlineData(NodeKind.JewelSocket, "Jewel socket")]
    [InlineData(NodeKind.Keystone, "Keystone")]
    public void Names_the_node_kind(NodeKind kind, string label)
    {
        var cut = Render(Node(n => n.Kind == kind));
        Assert.Equal(label, cut.Find(".tooltip-kind").TextContent);
    }

    [Fact]
    public void Attributes_say_the_choice_is_made_in_game()
    {
        var cut = Render(Node(n => n.IsAttribute));
        Assert.Equal("Attribute (choose Str/Dex/Int in game)", cut.Find(".tooltip-kind").TextContent);
    }

    [Fact]
    public void Shows_the_build_entry_note_weapon_set_and_levels()
    {
        var entry = new BuildPassive
        {
            Id = "x",
            AdditionalText = "Take this <b>{<gold>{early}}",
            LevelInterval = JsonDocument.Parse("[10, 20]").RootElement,
        };
        var cut = Render(Node(n => n.Kind == NodeKind.Small), p => p.Add(x => x.Entry, entry).Add(x => x.WeaponSet, 2));

        Assert.Equal("Take this early", cut.Find(".tooltip-note").TextContent);
        var meta = cut.FindAll(".tooltip-meta").Select(e => e.TextContent).ToList();
        Assert.Equal(["Weapon set 2", "Levels 10–20"], meta);
    }

    [Fact]
    public void A_single_level_reads_as_from_that_level()
    {
        var entry = new BuildPassive { Id = "x", LevelInterval = JsonDocument.Parse("12").RootElement };
        var cut = Render(Node(n => n.Kind == NodeKind.Small), p => p.Add(x => x.Entry, entry));
        Assert.Equal("Levels 12+", cut.Find(".tooltip-meta").TextContent);
    }

    [Theory]
    [InlineData(false, false, 0, false, "Not available for this class/ascendancy")]
    [InlineData(true, false, 1, true, "Click to remove 1 point")]
    [InlineData(true, false, 2, true, "Click to remove 2 points")]
    [InlineData(true, false, 1, false, "Click to allocate 1 point")]
    [InlineData(true, false, 0, false, "Not reachable")]
    public void Says_what_a_click_would_do(bool selectable, bool allocated, int change, bool removes, string text)
    {
        var cut = Render(Node(n => n.Kind == NodeKind.Small), p => p
            .Add(x => x.Selectable, selectable).Add(x => x.Allocated, allocated)
            .Add(x => x.Change, change).Add(x => x.Removes, removes));
        Assert.Equal(text, cut.Find(".tooltip-action").TextContent);
    }

    [Fact]
    public void An_allocated_start_is_always_allocated()
    {
        var cut = Render(Node(n => n.Kind == NodeKind.ClassStart), p => p.Add(x => x.Selectable, true).Add(x => x.Allocated, true));
        Assert.Equal("Always allocated", cut.Find(".tooltip-action").TextContent);
    }

    [Fact]
    public void A_locked_node_names_what_unlocks_it()
    {
        var cut = Render(Node(n => n.Kind == NodeKind.Small), p => p
            .Add(x => x.Selectable, true).Add(x => x.LockedBy, ["Alpha", "Beta"]));
        Assert.Equal("Requires Alpha or Beta", cut.Find(".tooltip-action").TextContent);
    }

    [Fact]
    public void Docked_sheet_has_a_close_and_an_action_button()
    {
        var actions = 0;
        var closes = 0;
        var cut = Render(Node(n => n.Kind == NodeKind.Small), p => p
            .Add(x => x.Docked, true).Add(x => x.Selectable, true).Add(x => x.Change, 2)
            .Add(x => x.Hover, new TreeView.NodeHover(1, 5, 5))
            .Add(x => x.OnAction, () => actions++).Add(x => x.OnClose, () => closes++));

        Assert.Contains("sheet", cut.Find(".tooltip").ClassName);
        Assert.Null(cut.Find(".tooltip").GetAttribute("style")); // docked: not placed at the mouse
        Assert.Equal("Take 2 points", cut.Find(".sheet-action").TextContent);
        cut.Find(".sheet-action").Click();
        cut.Find(".sheet-close").Click();
        Assert.Equal((1, 1), (actions, closes));
    }

    [Fact]
    public void Docked_sheet_without_an_action_explains_why_with_tap_wording()
    {
        var cut = Render(Node(n => n.Kind == NodeKind.Small), p => p
            .Add(x => x.Docked, true).Add(x => x.Selectable, true).Add(x => x.Change, 1).Add(x => x.Removes, true)
            .Add(x => x.Allocated, true));
        Assert.Equal("Remove 1 point", cut.Find(".sheet-action").TextContent);

        cut.Render(p => p.Add(x => x.Change, 0).Add(x => x.Removes, false).Add(x => x.Allocated, false));
        Assert.Empty(cut.FindAll(".sheet-action"));
        Assert.Equal("Not reachable", cut.Find(".tooltip-action").TextContent);
    }

    [Fact]
    public void A_node_without_a_name_shows_its_id()
    {
        var unnamed = Node(n => n.Name.Length == 0);
        var cut = Render(unnamed);
        Assert.Equal(unnamed.Id, cut.Find(".tooltip-title").TextContent.Trim());
    }
}
