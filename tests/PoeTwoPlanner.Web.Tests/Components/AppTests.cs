using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using PoeTwoPlanner.Web.Layout;
using PoeTwoPlanner.Web.Pages;

namespace PoeTwoPlanner.Web.Tests.Components;

public sealed class AppTests : IDisposable
{
    private readonly PlannerHarness ctx = new();

    public void Dispose() => ctx.Dispose();

    [Fact]
    public void The_root_url_routes_to_the_planner()
    {
        var cut = ctx.Render<App>();
        cut.WaitForElement(".planner", TimeSpan.FromSeconds(30));
        Assert.Single(cut.FindComponents<Planner>());
    }

    [Fact]
    public void Unknown_urls_show_the_not_found_page()
    {
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/nowhere");
        var cut = ctx.Render<App>();
        Assert.Equal("Not Found", cut.Find("h3").TextContent);
    }

    [Fact]
    public void The_layout_renders_the_page_body()
    {
        var cut = ctx.Render<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<p>body</p>"))));
        Assert.Equal("body", cut.Find("p").TextContent);
    }
}
