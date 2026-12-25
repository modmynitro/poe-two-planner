using System.Globalization;
using System.Text.RegularExpressions;
using PoeTwoPlanner.Core.Character;
using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Core.Tree;
using PoeTwoPlanner.Web.Services;

namespace PoeTwoPlanner.Web.Tests;

public sealed partial class SvgMarkupTests(TreeFixture f) : IClassFixture<TreeFixture>
{
    private static readonly IReadOnlyDictionary<int, int> NoWeaponSets = new Dictionary<int, int>();

    private Allocation Titan() => new(f.Tree, f.ClassIndex("Warrior"), "Warrior1");

    private static IEnumerable<int> HitSkills(string markup) =>
        DataS().Matches(markup).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));

    [Fact]
    public void Visibility_hides_detached_and_other_ascendancy_nodes()
    {
        var a = Titan();
        Assert.True(SvgMarkup.IsVisible(f.Tree[f.Skill("melee17")], a));
        Assert.True(SvgMarkup.IsVisible(f.Tree[f.Skill("AscendancyWarrior1Small1")], a));
        Assert.False(SvgMarkup.IsVisible(f.Tree[f.Skill("AscendancyWarrior2Small1")], a));
        Assert.False(SvgMarkup.IsVisible(f.Tree.Nodes.First(n => n.IsDetached), a));
        // Oracle-only nodes appear only with the Oracle ascendancy.
        var oracleOnly = f.Tree.Nodes.First(n => n.RequiredAscendancyId == "Druid1" && !n.IsDetached);
        Assert.False(SvgMarkup.IsVisible(oracleOnly, a));
        Assert.True(SvgMarkup.IsVisible(oracleOnly, new Allocation(f.Tree, f.ClassIndex("Druid"), "Druid1")));
    }

    [Fact]
    public void Hit_layer_has_one_target_per_visible_node()
    {
        var a = Titan();
        var markup = new SvgMarkup(f.Tree, f.Art).Hits(a);
        var skills = HitSkills(markup).ToList();

        Assert.Equal(f.Tree.Nodes.Count(n => SvgMarkup.IsVisible(n, a)), skills.Count);
        Assert.Equal(skills.Count, skills.Distinct().Count());
        Assert.DoesNotContain(f.Skill("AscendancyWarrior2Small1"), skills);
        // Other classes' starts are visible but not clickable.
        var otherStart = f.Tree.ClassStart(f.ClassIndex("Witch"));
        Assert.Contains($"data-s=\"{otherStart.Skill}\" class=\"off\"", markup);
    }

    [Fact]
    public void Allocated_layers_only_contain_allocated_nodes()
    {
        var a = Titan();
        var svg = new SvgMarkup(f.Tree, f.Art);
        var before = svg.AllocatedEdges(a);

        a.Toggle(f.Skill("melee17"));

        var edges = svg.AllocatedEdges(a);
        Assert.Equal("", before);
        Assert.Equal(a.Allocated.Count - 2, Regex.Matches(edges, "<path ").Count); // a tree: edges = nodes - 1, per root
        Assert.All(Regex.Matches(edges, "class=\"([^\"]+)\"").Select(m => m.Groups[1].Value), c => Assert.StartsWith("e a", c));
        Assert.Contains("<use href=\"#s", svg.AllocatedNodes(a));
    }

    [Fact]
    public void Static_layers_cover_the_whole_visible_tree()
    {
        var a = Titan();
        var svg = new SvgMarkup(f.Tree, f.Art);
        var visibleEdges = f.Tree.Edges.Count(e => SvgMarkup.IsVisible(f.Tree[e.From], a) && SvgMarkup.IsVisible(f.Tree[e.To], a));

        Assert.Equal(visibleEdges, Regex.Matches(svg.StaticEdges(a), "<path ").Count);
        Assert.Contains("class=\"e asc\"", svg.StaticEdges(a));
        Assert.Contains("<use href=\"#s", svg.StaticNodes(a));
    }

    [Fact]
    public void Without_art_nodes_fall_back_to_shapes()
    {
        var a = Titan();
        var svg = new SvgMarkup(f.Tree, art: null);

        Assert.Equal("", svg.Defs());
        var nodes = svg.StaticNodes(a);
        Assert.DoesNotContain("<use", nodes);
        Assert.Contains("class=\"n keystone\"", nodes);
        Assert.Contains("class=\"n small attr\"", nodes);
        Assert.Contains("class=\"n start off\"", nodes);
        Assert.Equal(50, svg.HitRadius(f.Tree[f.Skill("melee17")]));
    }

    [Fact]
    public void Defs_has_a_symbol_for_every_sprite_and_uses_point_at_them()
    {
        var svg = new SvgMarkup(f.Tree, f.Art);
        var defs = svg.Defs();
        var symbols = SymbolId().Matches(defs).Select(m => m.Groups[1].Value).ToHashSet();

        Assert.Equal(f.Art.ActiveIcons.Frames.Count + f.Art.InactiveIcons.Frames.Count + f.Art.Frames.Frames.Count, symbols.Count);
        Assert.Contains("href=\"" + TreeService.AssetBase + f.Art.Frames.Image + "\"", defs);
        var uses = UseHref().Matches(svg.StaticNodes(Titan())).Select(m => m.Groups[1].Value).ToHashSet();
        Assert.Subset(symbols, uses);
    }

    [Fact]
    public void Straight_and_arc_edges_get_matching_path_data()
    {
        var svg = new SvgMarkup(f.Tree, f.Art);
        var line = f.Tree.Edges.First(e => e.Arc is null);
        var arc = f.Tree.Edges.First(e => e.Arc is not null);

        Assert.Matches(@"^M-?[\d.]+ -?[\d.]+L-?[\d.]+ -?[\d.]+$", svg.PathData(line));
        Assert.Matches(@"^M-?[\d.]+ -?[\d.]+A[\d.]+ [\d.]+ 0 0 [01] -?[\d.]+ -?[\d.]+$", svg.PathData(arc));

        // Swapping the ends flips the sweep, so the arc bends the same way.
        var reversed = svg.PathData(arc with { From = arc.To, To = arc.From });
        Assert.NotEqual(svg.PathData(arc)[^1..], reversed);
        Assert.NotEqual(Regex.Match(svg.PathData(arc), " 0 0 ([01]) ").Groups[1].Value,
                        Regex.Match(reversed, " 0 0 ([01]) ").Groups[1].Value);
    }

    [Fact]
    public void Marks_ring_weapon_sets_only_on_allocated_nodes()
    {
        var a = Titan();
        var melee = f.Skill("melee17");
        a.Toggle(melee);
        var notAllocated = f.Skill("witch595");
        var svg = new SvgMarkup(f.Tree, f.Art);

        var marks = svg.Marks(a, new Dictionary<int, int> { [melee] = 2, [notAllocated] = 1 }, null, null);

        Assert.Single(Regex.Matches(marks, "class=\"ring ws2\""));
        Assert.DoesNotContain("ws1", marks);
    }

    [Fact]
    public void Marks_ring_search_matches_case_insensitively()
    {
        var a = Titan();
        var svg = new SvgMarkup(f.Tree, f.Art);
        var expected = f.Tree.Nodes.Count(n => SvgMarkup.IsVisible(n, a) && SvgMarkup.Matches(n, "resolute technique"));

        Assert.True(expected > 0);
        Assert.Equal(expected, Regex.Matches(svg.Marks(a, NoWeaponSets, "  Resolute Technique ", null), "ring match").Count);
        Assert.Equal("", svg.Marks(a, NoWeaponSets, "   ", null));
    }

    [Fact]
    public void Marks_show_differences_and_number_the_first_steps()
    {
        var plan = Titan();
        // A long plan: walk far from the start so there are more steps than get numbers.
        var far = f.Tree.Nodes.Where(n => !n.IsAscendancy && plan.IsSelectable(n.Skill))
            .Select(n => (n, path: plan.PathTo(n.Skill))).Where(x => x.path.Count > SvgMarkup.NumberedSteps + 5)
            .Select(x => x.n).First();
        plan.Toggle(far.Skill);
        var witchStart = f.Tree[f.Skill("witch595")];
        var extra = witchStart.Neighbors.First(n => !f.Tree[n].IsClassStart);
        var character = new CharacterSnapshot(plan.ClassIndex, plan.AscendancyId, new HashSet<int> { extra },
            new Dictionary<int, int>(), "test", []);
        var diff = PlanComparison.Compare(plan, character, NoWeaponSets);

        var marks = new SvgMarkup(f.Tree, f.Art).Marks(plan, NoWeaponSets, null, diff);

        Assert.Equal(diff.Missing.Count, Regex.Matches(marks, "ring missing").Count);
        Assert.Single(Regex.Matches(marks, "ring extra"));
        var numbers = Regex.Matches(marks, "<text class=\"step\"[^>]*>(\\d+)</text>").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal(Enumerable.Range(1, SvgMarkup.NumberedSteps), numbers);
    }

    [Fact]
    public void Numbers_use_invariant_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal("1.5", SvgMarkup.F(1.54));
            Assert.Equal("-3", SvgMarkup.F(-3.0));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [GeneratedRegex("data-s=\"(\\d+)\"")]
    private static partial Regex DataS();

    [GeneratedRegex("<symbol id=\"(s\\d+)\"")]
    private static partial Regex SymbolId();

    [GeneratedRegex("<use href=\"#(s\\d+)\"")]
    private static partial Regex UseHref();
}
