using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using PoeTwoPlanner.Core.Character;
using PoeTwoPlanner.Core.Planning;
using PoeTwoPlanner.Web.Components;

namespace PoeTwoPlanner.Web.Tests.Components;

public sealed class TreeViewTests(TreeFixture f) : IClassFixture<TreeFixture>, IDisposable
{
    private readonly PlannerHarness ctx = new();

    public void Dispose() => ctx.Dispose();

    private int Warrior => f.ClassIndex("Warrior");

    private IRenderedComponent<TreeView> Render(Allocation allocation, Action<ComponentParameterCollectionBuilder<TreeView>>? more = null) =>
        ctx.Render<TreeView>(p =>
        {
            p.Add(x => x.Tree, f.Tree).Add(x => x.Art, f.Art).Add(x => x.Allocation, allocation);
            more?.Invoke(p);
        });

    [Fact]
    public void Draws_the_tree_layers_and_starts_pan_and_zoom()
    {
        var cut = Render(new Allocation(f.Tree, Warrior));

        Assert.Equal(2, cut.FindAll("g.edges").Count);
        Assert.Equal(2, cut.FindAll("g.nodes").Count);
        Assert.NotEmpty(cut.FindAll("g.hits [data-s]"));
        Assert.True(cut.Instance.Ready.IsCompletedSuccessfully);

        var init = Assert.Single(ctx.Module.Invocations["init"]);
        Assert.IsType<ElementReference>(init.Arguments[0]);
        Assert.IsType<DotNetObjectReference<TreeView>>(init.Arguments[1]);
    }

    [Fact]
    public void Allocated_nodes_preview_selection_and_differences_are_drawn()
    {
        var a = new Allocation(f.Tree, Warrior);
        var target = f.Tree.Nodes.First(n => a.PathTo(n.Skill).Count == 3);
        var path = a.PathTo(target.Skill);
        var character = new CharacterSnapshot(Warrior, null, new HashSet<int>([path[0]]), new Dictionary<int, int>(), "x", []);
        a.Toggle(path[0]);

        var cut = Render(a, p => p
            .Add(x => x.Preview, a.PathTo(target.Skill)).Add(x => x.PreviewRemoves, false)
            .Add(x => x.Selected, target.Skill)
            .Add(x => x.Diff, PlanComparison.Compare(a, character, new Dictionary<int, int>())));

        Assert.Equal(2, cut.FindAll("g.preview.add circle").Count);
        Assert.NotEmpty(cut.FindAll("g.preview.add path"));
        Assert.Single(cut.FindAll("circle.selected"));
        Assert.Empty(cut.FindAll(".marks .extra, .marks .missing")); // character matches the plan

        cut.Render(p => p.Add(x => x.PreviewRemoves, true));
        Assert.NotEmpty(cut.FindAll("g.preview.rem circle"));
        cut.Render(p => p.Add(x => x.Preview, Array.Empty<int>()).Add(x => x.Selected, null));
        Assert.Empty(cut.FindAll("g.preview"));
        Assert.Empty(cut.FindAll("circle.selected"));
    }

    [Fact]
    public void Redraws_when_the_allocation_changes()
    {
        var a = new Allocation(f.Tree, Warrior);
        var cut = Render(a);
        var before = cut.FindAll("g.nodes")[1].InnerHtml;

        a.Toggle(f.Tree.Nodes.First(n => a.PathTo(n.Skill).Count == 2).Skill);
        cut.Render();
        Assert.NotEqual(before, cut.FindAll("g.nodes")[1].InnerHtml);

        // Another class redraws the unallocated layers too.
        var staticBefore = cut.Find("g.hits").InnerHtml;
        cut.Render(p => p.Add(x => x.Allocation, new Allocation(f.Tree, f.ClassIndex("Witch"), "Witch1")));
        Assert.NotEqual(staticBefore, cut.Find("g.hits").InnerHtml);

        // Plain shapes without the art.
        cut.Render(p => p.Add(x => x.Art, null));
        Assert.DoesNotContain("<image", cut.Find("g.nodes").InnerHtml);
    }

    [Fact]
    public async Task Javascript_events_reach_the_callbacks()
    {
        var (clicked, tapped) = ((int?)null, (int?)-1);
        var hovers = new List<TreeView.NodeHover?>();
        var cut = Render(new Allocation(f.Tree, Warrior), p => p
            .Add(x => x.OnNodeClicked, (int s) => clicked = s)
            .Add(x => x.OnNodeHovered, (TreeView.NodeHover? h) => hovers.Add(h))
            .Add(x => x.OnNodeTapped, (int? s) => tapped = s));

        await cut.InvokeAsync(() => cut.Instance.OnNodeClick(7));
        await cut.InvokeAsync(() => cut.Instance.OnNodeHover(8, 1, 2));
        await cut.InvokeAsync(() => cut.Instance.OnNodeLeave());
        await cut.InvokeAsync(() => cut.Instance.OnNodeTap(null));

        Assert.Equal(7, clicked);
        Assert.Equal([new TreeView.NodeHover(8, 1, 2), null], hovers);
        Assert.Null(tapped);
    }

    [Fact]
    public async Task Moves_the_view()
    {
        var cut = Render(new Allocation(f.Tree, Warrior));
        var start = f.Tree.ClassStart(Warrior);

        await cut.InvokeAsync(() => cut.Instance.FitAsync());
        await cut.InvokeAsync(() => cut.Instance.ZoomAsync(0.5));
        await cut.InvokeAsync(() => cut.Instance.FocusAsync(start.Skill, 3000));
        await cut.InvokeAsync(() => cut.Instance.FocusAsync(-1, 3000)); // unknown node: nothing

        Assert.Single(ctx.View.Invocations["fit"]);
        Assert.Equal([0.5], ctx.View.Invocations["zoom"].Single().Arguments);
        Assert.Equal([start.X, start.Y, 3000.0], Assert.Single(ctx.View.Invocations["focus"]).Arguments);
    }

    [Fact]
    public async Task A_failing_view_call_is_ignored()
    {
        ctx.View.SetupVoid("zoom", _ => true).SetException(PlannerHarness.JsError());
        var cut = Render(new Allocation(f.Tree, Warrior));
        await cut.InvokeAsync(() => cut.Instance.ZoomAsync(2));
        Assert.Single(ctx.View.Invocations["zoom"]);
    }

    [Fact]
    public async Task Without_its_script_the_tree_still_renders_and_is_ready()
    {
        using var broken = new PlannerHarness(scriptLoads: false);
        var cut = broken.Render<TreeView>(p => p.Add(x => x.Tree, f.Tree).Add(x => x.Allocation, new Allocation(f.Tree, Warrior)));

        Assert.True(cut.Instance.Ready.IsCompleted);
        Assert.NotEmpty(cut.FindAll("g.hits [data-s]"));
        await cut.InvokeAsync(() => cut.Instance.FitAsync()); // no view: nothing happens
    }

    [Fact]
    public async Task Disposing_releases_the_javascript_objects()
    {
        var cut = Render(new Allocation(f.Tree, Warrior));
        await cut.Instance.DisposeAsync();
    }
}
