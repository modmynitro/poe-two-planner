using System.Globalization;
using Bunit;
using PoeTwoPlanner.Core.Build;
using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Web.Components;
using PoeTwoPlanner.Web.Pages;

namespace PoeTwoPlanner.Web.Tests.Components;

public sealed class PlannerTests(TreeFixture f) : IClassFixture<TreeFixture>, IDisposable
{
    private readonly PlannerHarness ctx = new();

    public void Dispose() => ctx.Dispose();

    private const string WitchBuild = """{"name": "Lich", "ascendancy": "Witch3", "passives": ["spells18", "spells15", "mana25"]}""";

    private IRenderedComponent<Planner> RenderPlanner() => ctx.RenderPlanner();

    private static string Points(IRenderedComponent<Planner> cut) => cut.Find(".points strong").TextContent;

    private static string Messages(IRenderedComponent<Planner> cut) =>
        string.Join(" | ", cut.FindAll(".messages p").Select(e => e.TextContent));

    // The class shown, read from its ascendancies: after a change event Blazor leaves the select's value attribute
    // as the browser already shows it, so the markup keeps the old value.
    private static string AscendancyOptions(IRenderedComponent<Planner> cut) =>
        string.Join(",", cut.FindAll("select")[1].QuerySelectorAll("option").Select(o => o.TextContent));

    private static TreeView View(IRenderedComponent<Planner> cut) => cut.FindComponent<TreeView>().Instance;

    // An unallocated node a few steps from the current start.
    private int NodeAt(IRenderedComponent<Planner> cut, int steps)
    {
        var a = new Allocation(f.Tree, int.Parse(cut.Find("select").GetAttribute("value")!, CultureInfo.InvariantCulture));
        return f.Tree.Nodes.First(n => !n.IsAscendancy && a.PathTo(n.Skill).Count == steps).Skill;
    }

    [Fact]
    public void Starts_as_an_empty_warrior_plan()
    {
        var cut = RenderPlanner();
        Assert.Equal(f.ClassIndex("Warrior").ToString(CultureInfo.InvariantCulture), cut.Find("select").GetAttribute("value"));
        Assert.Equal("0", Points(cut));
        Assert.Equal("0 pts", cut.Find(".points-chip").TextContent.Trim());
        Assert.Empty(cut.FindAll(".messages"));
    }

    [Fact]
    public void A_tree_that_does_not_load_is_reported()
    {
        using var broken = new PlannerHarness(new FixtureFiles());
        broken.Files.Fail("data/tree.json");
        var cut = broken.Render<Planner>();
        cut.WaitForAssertion(() => Assert.Contains("Could not load the passive tree", cut.Find(".center-message.error").TextContent));
    }

    [Fact]
    public void A_script_that_does_not_load_is_reported()
    {
        using var broken = new PlannerHarness(scriptLoads: false);
        var cut = broken.Render<Planner>();
        cut.WaitForAssertion(() => Assert.Contains("the page script did not load", cut.Find(".center-message.error").TextContent));
    }

    [Fact]
    public void Restores_the_saved_draft()
    {
        ctx.Draft(WitchBuild);
        var cut = RenderPlanner();
        cut.WaitForAssertion(() => Assert.Equal("3", Points(cut)));
        Assert.Equal(f.ClassIndex("Witch").ToString(CultureInfo.InvariantCulture), cut.Find("select").GetAttribute("value"));
        Assert.Equal("Witch3", cut.FindAll("select")[1].GetAttribute("value"));
        Assert.Equal("Lich", cut.Find("input").GetAttribute("value"));
    }

    [Fact]
    public void A_broken_draft_is_ignored()
    {
        ctx.Draft("{ not json");
        var cut = RenderPlanner();
        Assert.Equal("0", Points(cut));
        Assert.Empty(cut.FindAll(".messages"));
    }

    [Fact]
    public void Blocked_storage_shows_a_warning_and_the_planner_keeps_working()
    {
        ctx.Module.Setup<string?>("loadDraft", PlannerHarness.DraftKey).SetException(PlannerHarness.JsError("SecurityError"));
        ctx.Module.SetupVoid("saveDraft", _ => true).SetException(PlannerHarness.JsError("SecurityError"));
        var cut = RenderPlanner();
        cut.WaitForAssertion(() => Assert.Contains("does not let the planner save", Messages(cut)));

        cut.InvokeAsync(() => View(cut).OnNodeClick(NodeAt(cut, 2)));
        Assert.Equal("2", Points(cut));
        Assert.Single(cut.FindAll(".messages p")); // warned once
    }

    [Fact]
    public void Clicking_a_node_takes_the_path_and_saves_the_draft()
    {
        var cut = RenderPlanner();
        var target = NodeAt(cut, 3);
        cut.InvokeAsync(() => View(cut).OnNodeClick(target));

        Assert.Equal("3", Points(cut));
        Assert.Equal("3 pts", cut.Find(".points-chip").TextContent.Trim());
        Assert.Contains($"\"{f.Tree[target].Id}\"", ctx.Saved(PlannerHarness.DraftKey));

        // Clicking it again removes it.
        cut.InvokeAsync(() => View(cut).OnNodeClick(target));
        Assert.Equal("2", Points(cut));
    }

    [Fact]
    public void Hovering_shows_a_tooltip_with_the_preview()
    {
        var cut = RenderPlanner();
        var target = NodeAt(cut, 2);
        cut.InvokeAsync(() => View(cut).OnNodeHover(target, 300, 200));

        Assert.Equal("Click to allocate 2 points", cut.Find(".tooltip .tooltip-action").TextContent);
        Assert.Equal(2, cut.FindAll("g.preview.add circle").Count);

        cut.InvokeAsync(() => View(cut).OnNodeLeave());
        Assert.Empty(cut.FindAll(".tooltip"));
        Assert.Empty(cut.FindAll("g.preview"));
    }

    [Fact]
    public void Tapping_selects_and_a_second_tap_takes_the_node()
    {
        var cut = RenderPlanner();
        var target = NodeAt(cut, 2);

        cut.InvokeAsync(() => View(cut).OnNodeTap(target));
        Assert.Equal("0", Points(cut));
        Assert.Equal("Take 2 points", cut.Find(".sheet .sheet-action").TextContent);
        Assert.Single(cut.FindAll("circle.selected"));

        cut.InvokeAsync(() => View(cut).OnNodeTap(target));
        Assert.Equal("2", Points(cut));
        Assert.Empty(cut.FindAll(".sheet"));
    }

    [Fact]
    public void The_sheet_buttons_take_and_close()
    {
        var cut = RenderPlanner();
        var target = NodeAt(cut, 2);

        cut.InvokeAsync(() => View(cut).OnNodeTap(target));
        cut.Find(".sheet-action").Click();
        Assert.Equal("2", Points(cut));

        cut.InvokeAsync(() => View(cut).OnNodeTap(target));
        Assert.Equal("Remove 1 point", cut.Find(".sheet-action").TextContent);
        cut.Find(".sheet-close").Click();
        Assert.Empty(cut.FindAll(".sheet"));

        // A tap on empty space clears the selection too.
        cut.InvokeAsync(() => View(cut).OnNodeTap(target));
        cut.InvokeAsync(() => View(cut).OnNodeTap(null));
        Assert.Empty(cut.FindAll(".sheet"));
        Assert.Equal("2", Points(cut));
    }

    [Fact]
    public void Changing_class_keeps_the_passives()
    {
        var cut = RenderPlanner();
        cut.InvokeAsync(() => View(cut).OnNodeClick(NodeAt(cut, 3)));

        cut.Find("select").Change(f.ClassIndex("Witch").ToString(CultureInfo.InvariantCulture));
        Assert.Contains("Infernalist", AscendancyOptions(cut));
        Assert.Equal("3", Points(cut));
        Assert.Contains("3 allocated passive(s) are not connected to the Witch start.", Messages(cut));

        // The same class again changes nothing.
        cut.Find("select").Change(f.ClassIndex("Witch").ToString(CultureInfo.InvariantCulture));
        Assert.Equal("3", Points(cut));
    }

    [Fact]
    public void Changing_class_asks_before_dropping_ascendancy_points()
    {
        ctx.Draft(WitchBuild);
        var cut = RenderPlanner();
        cut.WaitForAssertion(() => Assert.Equal("3", Points(cut)));
        cut.FindAll("select")[1].Change("Witch1");
        var asc = f.Tree.Nodes.First(n => n.AscendancyId == "Witch1" && n.Neighbors.Contains(f.Tree.AscendancyStart("Witch1")!.Skill));
        cut.InvokeAsync(() => View(cut).OnNodeClick(asc.Skill));
        Assert.Equal("1", cut.FindAll(".points strong")[1].TextContent);

        ctx.Confirm(false);
        cut.Find("select").Change(f.ClassIndex("Warrior").ToString(CultureInfo.InvariantCulture));
        Assert.Equal(f.ClassIndex("Witch").ToString(CultureInfo.InvariantCulture), cut.Find("select").GetAttribute("value"));
        Assert.Equal("1", cut.FindAll(".points strong")[1].TextContent);
    }

    [Fact]
    public void Picking_an_ascendancy_shows_its_points_and_focus_button()
    {
        var cut = RenderPlanner();
        Assert.DoesNotContain(cut.FindAll(".zoom-controls button"), b => b.TextContent == "Ascendancy");

        cut.FindAll("select")[1].Change("Warrior1");
        Assert.Contains("· 0 asc", cut.Find(".points-chip").TextContent);
        cut.FindAll(".zoom-controls button").Single(b => b.TextContent == "Ascendancy").Click();
        Assert.Single(ctx.View.Invocations["focus"]);

        cut.FindAll("select")[1].Change("");
        Assert.DoesNotContain("asc", cut.Find(".points-chip").TextContent);
    }

    [Fact]
    public void Zoom_buttons_move_the_view()
    {
        var cut = RenderPlanner();
        foreach (var b in cut.FindAll(".zoom-controls button").ToList()) b.Click();
        Assert.Equal(2, ctx.View.Invocations["zoom"].Count);
        Assert.Single(ctx.View.Invocations["fit"]);
        var start = f.Tree.ClassStart(f.ClassIndex("Warrior"));
        Assert.Equal([start.X, start.Y, 9000.0], ctx.View.Invocations["focus"].Single().Arguments);
    }

    [Fact]
    public void On_a_phone_the_view_starts_at_the_class()
    {
        ctx.Narrow(true);
        var cut = RenderPlanner();
        var start = f.Tree.ClassStart(f.ClassIndex("Warrior"));
        cut.WaitForAssertion(() => Assert.Equal([start.X, start.Y, 2500.0], ctx.View.Invocations["focus"].Single().Arguments));

        cut.Find(".mobile-bar button").Click();
        Assert.Contains("panel-open", cut.Find(".planner").ClassName);
        cut.Find(".close-panel").Click();
        Assert.DoesNotContain("panel-open", cut.Find(".planner").ClassName);
    }

    [Fact]
    public void On_a_wide_screen_the_view_shows_the_whole_tree()
    {
        ctx.Module.Setup<bool>("isNarrow").SetException(PlannerHarness.JsError());
        RenderPlanner();
        Assert.Empty(ctx.View.Invocations["focus"]);
    }

    [Fact]
    public void Pasting_a_build_imports_it()
    {
        var cut = RenderPlanner();
        cut.FindAll(".actions button").Single(b => b.TextContent == "Paste JSON").Click();
        Assert.True(cut.Find(".paste button").HasAttribute("disabled"));

        cut.Find(".paste textarea").Change("""
            {"name": "Guide", "author": "Someone", "description": "Read <b>{this}", "link": "https://example.com/guide",
             "ascendancy": "Witch3b", "passives": ["spells18", "nope1", {"id": "spells15", "weapon_set": 1}],
             "skills": [{"id": "Fireball"}]}
            """);
        cut.Find(".paste button").Click();

        Assert.Equal("Imported \"Guide\" from pasted JSON.", cut.Find(".status").TextContent);
        Assert.Empty(cut.FindAll(".paste"));
        var messages = Messages(cut);
        Assert.Contains("no passives for Abyssal Lich", messages);
        Assert.Contains("1 passive(s) are not in this tree version and were kept as-is: nope1", messages);
        Assert.Equal("by Someone", cut.Find(".build-info p").TextContent);
        Assert.Equal("Read this", cut.Find(".build-info .description").TextContent);
        Assert.Equal("https://example.com/guide", cut.Find(".build-info a").GetAttribute("href"));
        Assert.Contains("1 skills and inventory hints are kept on export.", cut.Find(".build-info .hint").TextContent);

        // The weapon set shows in the tooltip.
        cut.InvokeAsync(() => View(cut).OnNodeHover(f.Tree.TryGetById("spells15", out var n) ? n.Skill : 0, 1, 1));
        Assert.Equal("Weapon set 1", cut.Find(".tooltip-meta").TextContent);
    }

    [Fact]
    public void A_bad_paste_is_an_error_and_stays_open()
    {
        var cut = RenderPlanner();
        cut.FindAll(".actions button").Single(b => b.TextContent == "Paste JSON").Click();
        cut.Find(".paste textarea").Change("""{"name": "x", "passives": [null]}""");
        cut.Find(".paste button").Click();

        Assert.Contains("Could not import pasted JSON.", cut.Find(".messages .error").TextContent);
        Assert.Single(cut.FindAll(".paste"));
    }

    [Fact]
    public void A_build_without_ascendancy_says_the_class_was_guessed()
    {
        var cut = RenderPlanner();
        cut.FindAll(".actions button").Single(b => b.TextContent == "Paste JSON").Click();
        cut.Find(".paste textarea").Change("""{"name": "x", "ascendancy": "Witch9", "passives": ["spells18"]}""");
        cut.Find(".paste button").Click();
        Assert.Contains("Unknown ascendancy \"Witch9\"", Messages(cut));

        cut.FindAll(".actions button").Single(b => b.TextContent == "Paste JSON").Click();
        cut.Find(".paste textarea").Change("""{"name": "x", "passives": ["spells18", "AscendancyWarrior1Small3"]}""");
        cut.Find(".paste button").Click();
        Assert.Contains("the class was guessed from the passives", Messages(cut));
    }

    [Fact]
    public void Importing_a_file_reads_it()
    {
        var cut = RenderPlanner();
        cut.FindComponent<Microsoft.AspNetCore.Components.Forms.InputFile>()
            .UploadFiles(InputFileContent.CreateFromText(WitchBuild, "lich.build"));

        cut.WaitForAssertion(() => Assert.Equal("Imported \"Lich\" from lich.build.", cut.Find(".status").TextContent));
        Assert.Equal("3", Points(cut));
        Assert.Contains("\"Witch3\"", ctx.Saved(PlannerHarness.DraftKey));
    }

    [Fact]
    public void Exporting_downloads_the_build()
    {
        ctx.Draft(WitchBuild);
        var cut = RenderPlanner();
        cut.WaitForAssertion(() => Assert.Equal("3", Points(cut)));
        cut.Find("input").Change("My: build?");
        cut.FindAll(".actions button").Single(b => b.TextContent == "Export .build").Click();

        var download = ctx.Module.Invocations["download"].Single();
        Assert.Equal("My_ build_.build", download.Arguments[0]);
        var build = BuildSerializer.Deserialize((string)download.Arguments[1]!);
        Assert.Equal(("My: build?", "Witch3", 3), (build.Name, build.Ascendancy, build.Passives!.Count));
        Assert.StartsWith("Exported My_ build_.build", cut.Find(".status").TextContent);
    }

    [Fact]
    public void A_failed_download_suggests_copying()
    {
        ctx.Module.SetupVoid("download", _ => true).SetException(PlannerHarness.JsError("blocked"));
        var cut = RenderPlanner();
        cut.FindAll(".actions button").Single(b => b.TextContent == "Export .build").Click();
        Assert.Contains("Could not download New build.build: blocked. Use Copy instead.", Messages(cut));
    }

    [Fact]
    public void Copying_puts_the_json_on_the_clipboard()
    {
        var cut = RenderPlanner();
        cut.FindAll(".actions button").Single(b => b.TextContent == "Copy JSON").Click();
        Assert.Contains("\"New build\"", (string)ctx.Module.Invocations["copyText"].Single().Arguments[0]!);
        Assert.Equal("Copied the .build JSON to the clipboard.", cut.Find(".status").TextContent);

        ctx.Module.SetupVoid("copyText", _ => true).SetException(PlannerHarness.JsError("denied"));
        cut.FindAll(".actions button").Single(b => b.TextContent == "Copy JSON").Click();
        Assert.Contains("Could not copy to the clipboard: denied", Messages(cut));
    }

    [Theory]
    [InlineData(false, "3")]
    [InlineData(true, "0")]
    public void Reset_asks_first(bool confirmed, string pointsAfter)
    {
        ctx.Draft(WitchBuild);
        ctx.Confirm(confirmed);
        var cut = RenderPlanner();
        cut.WaitForAssertion(() => Assert.Equal("3", Points(cut)));
        cut.FindAll(".actions button").Single(b => b.TextContent == "Reset tree").Click();
        Assert.Equal(pointsAfter, Points(cut));
    }

    [Fact]
    public void A_confirm_box_that_fails_counts_as_no()
    {
        ctx.Draft(WitchBuild);
        ctx.JSInterop.Setup<bool>("confirm", _ => true).SetException(PlannerHarness.JsError());
        var cut = RenderPlanner();
        cut.WaitForAssertion(() => Assert.Equal("3", Points(cut)));
        cut.FindAll(".actions button").Single(b => b.TextContent == "Reset tree").Click();
        Assert.Equal("3", Points(cut));
    }

    [Fact]
    public void Searching_counts_the_matches()
    {
        var cut = RenderPlanner();
        cut.FindAll("input").Single(i => i.GetAttribute("placeholder")?.StartsWith("e.g.", StringComparison.Ordinal) == true).Input("Armour");
        Assert.Matches(@"^\d+ matching nodes highlighted$", cut.Find("section .hint").TextContent);
    }

    [Fact]
    public void Comparing_with_a_character_shows_the_differences_and_remembers_it()
    {
        ctx.Draft(WitchBuild);
        var cut = RenderPlanner();
        cut.WaitForAssertion(() => Assert.Equal("3", Points(cut)));

        const string character = """{"character": {"name": "Me", "class": "Lich", "passives": {"hashes": []}}}""";
        cut.Find(".sync textarea").Input(character);
        cut.Find(".sync button.primary").Click();

        Assert.Equal("3", cut.Find(".diff-counts .missing strong").TextContent);
        Assert.Equal(character, ctx.Saved(PlannerHarness.CharacterKey));
        Assert.NotEmpty(cut.FindAll(".legend .dot.missing"));

        // Hiding the differences takes them off the tree and the legend.
        cut.Find(".sync input[type=checkbox]").Change(false);
        Assert.Empty(cut.FindAll(".legend .dot.missing"));

        // Locating a next step selects it and moves the view there.
        cut.Find(".sync details[open] li button").Click();
        Assert.Single(cut.FindAll(".sheet"));
        Assert.Equal(5000.0, ctx.View.Invocations["focus"][^1].Arguments[2]);

        cut.FindAll(".sync .row button").Single(b => b.TextContent == "Clear").Click();
        Assert.Empty(cut.FindAll(".diff-counts"));
        Assert.Equal("", ctx.Saved(PlannerHarness.CharacterKey));
    }

    [Fact]
    public void A_bad_character_shows_an_error()
    {
        var cut = RenderPlanner();
        cut.Find(".sync textarea").Input("not a tree link");
        cut.Find(".sync button.primary").Click();
        Assert.NotEmpty(cut.Find(".sync .error").TextContent);
        Assert.Null(ctx.Saved(PlannerHarness.CharacterKey));
    }

    [Fact]
    public void Restores_the_saved_character()
    {
        ctx.StoredCharacter("""{"character": {"class": "Warrior", "passives": {"hashes": []}}}""");
        var cut = RenderPlanner();
        cut.WaitForAssertion(() => Assert.Equal("The character matches the plan.", cut.Find(".in-sync").TextContent));
    }

    [Fact]
    public async Task Disposing_releases_the_module()
    {
        var cut = RenderPlanner();
        await cut.Instance.DisposeAsync();
    }
}
