using Bunit;
using PoeTwoPlanner.Core.Character;
using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Web.Components;

namespace PoeTwoPlanner.Web.Tests.Components;

public sealed class CharacterSyncPanelTests(TreeFixture f) : BunitContext, IClassFixture<TreeFixture>
{
    private int Warrior => f.ClassIndex("Warrior");

    // A main-tree path of the given length from the Warrior start.
    private IReadOnlyList<int> Path(int length)
    {
        var a = new Allocation(f.Tree, Warrior);
        return a.PathTo(f.Tree.Nodes.First(n => !n.IsAscendancy && a.PathTo(n.Skill).Count == length).Skill);
    }

    private CharacterSnapshot Character(IEnumerable<int> nodes, int? classIndex = null, string? ascendancy = null,
                                        IReadOnlyList<int>? unknown = null) =>
        new(classIndex ?? Warrior, ascendancy, nodes.ToHashSet(), new Dictionary<int, int>(), "tree link", unknown ?? []);

    private IRenderedComponent<CharacterSyncPanel> Render(Allocation plan, CharacterSnapshot? character,
                                                          Action<ComponentParameterCollectionBuilder<CharacterSyncPanel>>? more = null) =>
        Render<CharacterSyncPanel>(p =>
        {
            p.Add(x => x.Tree, f.Tree).Add(x => x.PlanClassIndex, plan.ClassIndex).Add(x => x.PlanAscendancyId, plan.AscendancyId)
             .Add(x => x.Character, character)
             .Add(x => x.Comparison, character is null ? null : PlanComparison.Compare(plan, character, new Dictionary<int, int>()));
            more?.Invoke(p);
        });

    [Fact]
    public void Compare_is_disabled_until_something_is_pasted()
    {
        string? typed = null;
        var cut = Render(new Allocation(f.Tree, Warrior), null, p => p.Add(x => x.InputChanged, (string? s) => typed = s));
        Assert.True(cut.Find("button.primary").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".diff-counts"));

        cut.Find("textarea").Input("AAAABw");
        Assert.Equal("AAAABw", typed);

        cut.Render(p => p.Add(x => x.Input, "AAAABw"));
        Assert.False(cut.Find("button.primary").HasAttribute("disabled"));
    }

    [Fact]
    public void Compare_and_clear_raise_their_events()
    {
        var (compares, clears) = (0, 0);
        var cut = Render(new Allocation(f.Tree, Warrior), Character([]), p => p
            .Add(x => x.Input, "x").Add(x => x.OnCompare, () => compares++).Add(x => x.OnClear, () => clears++));
        cut.FindAll(".row button")[0].Click();
        cut.FindAll(".row button")[1].Click();
        Assert.Equal((1, 1), (compares, clears));
    }

    [Fact]
    public void Shows_the_error()
    {
        var cut = Render(new Allocation(f.Tree, Warrior), null, p => p.Add(x => x.Error, "Not a tree link."));
        Assert.Equal("Not a tree link.", cut.Find(".error").TextContent);
    }

    [Fact]
    public void A_matching_character_is_in_sync()
    {
        var path = Path(3);
        var plan = new Allocation(f.Tree, Warrior);
        plan.AllocateUnchecked(path);
        var cut = Render(plan, Character(path));

        Assert.Equal("The character matches the plan.", cut.Find(".in-sync").TextContent);
        Assert.Equal("From tree link: Warrior, 3 passives.", System.Text.RegularExpressions.Regex.Replace(cut.Find(".hint").TextContent, @"\s+", " ").Trim());
        Assert.Empty(cut.FindAll(".warning"));
        Assert.Empty(cut.FindAll("details"));
    }

    [Fact]
    public void Lists_next_steps_refunds_and_counts_and_locates_a_node()
    {
        var planned = Path(4);
        var plan = new Allocation(f.Tree, Warrior);
        plan.AllocateUnchecked(planned);
        // The character took the first two planned nodes and one off-plan node.
        var offPlan = f.Tree[f.Tree.ClassStart(Warrior).Skill].Neighbors.First(n => !planned.Contains(n) && plan.IsSelectable(n));
        var cut = Render(plan, Character([planned[0], planned[1], offPlan]), p => p.Add(x => x.OnLocate, (int s) => located = s));

        var counts = cut.FindAll(".diff-counts strong").Select(e => e.TextContent).ToList();
        Assert.Equal(["2", "1", "2"], counts);
        var summaries = cut.FindAll("summary").Select(e => e.TextContent).ToList();
        Assert.Equal(["Next steps (2)", "To refund (1)"], summaries);

        cut.Find("details[open] li button").Click();
        Assert.Equal(planned[2], located);
    }

    private int located;

    [Fact]
    public void Warns_about_class_mismatch_and_unknown_nodes()
    {
        var plan = new Allocation(f.Tree, Warrior, "Warrior1");
        var cut = Render(plan, Character([], f.ClassIndex("Witch"), "Witch1", unknown: [1, 2]));
        var warnings = cut.FindAll(".warning").Select(e => e.TextContent.Trim()).ToList();
        Assert.Contains("The plan is Titan (Warrior), the character is Infernalist (Witch).", warnings);
        Assert.Contains("2 passive(s) are not in this tree version and were ignored.", warnings);
    }

    [Fact]
    public void Lists_nodes_in_another_weapon_set_and_names_ascendancy_nodes()
    {
        var plan = new Allocation(f.Tree, Warrior, "Warrior1");
        var ascNode = f.Tree.Nodes.First(n => n.AscendancyId == "Warrior1" && plan.PathTo(n.Skill).Count == 1);
        plan.Toggle(ascNode.Skill);
        var character = new CharacterSnapshot(Warrior, "Warrior1", plan.Allocated.ToHashSet(),
            new Dictionary<int, int> { [ascNode.Skill] = 2 }, "tree link", []);
        var cut = Render<CharacterSyncPanel>(p => p
            .Add(x => x.Tree, f.Tree).Add(x => x.PlanClassIndex, Warrior).Add(x => x.PlanAscendancyId, "Warrior1")
            .Add(x => x.Character, character)
            .Add(x => x.Comparison, PlanComparison.Compare(plan, character, new Dictionary<int, int> { [ascNode.Skill] = 1 })));

        Assert.Equal("Different weapon set (1)", cut.Find("summary").TextContent);
        Assert.Equal($"{ascNode.Name} (ascendancy)", cut.Find(".node-list button").TextContent);
    }

    [Fact]
    public void The_show_on_tree_box_raises_its_event()
    {
        bool? shown = null;
        var cut = Render(new Allocation(f.Tree, Warrior), Character([]), p => p
            .Add(x => x.ShowOnTree, true).Add(x => x.ShowOnTreeChanged, (bool b) => shown = b));
        Assert.True(cut.Find("input[type=checkbox]").HasAttribute("checked"));
        cut.Find("input[type=checkbox]").Change(false);
        Assert.False(shown);
    }
}
