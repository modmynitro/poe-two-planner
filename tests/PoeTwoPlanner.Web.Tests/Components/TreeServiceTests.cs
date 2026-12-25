using Microsoft.Extensions.Logging.Abstractions;
using PoeTwoPlanner.Web.Services;

namespace PoeTwoPlanner.Web.Tests.Components;

public sealed class TreeServiceTests
{
    private static TreeService Service(FixtureFiles files) =>
        new(new HttpClient(files) { BaseAddress = new Uri("http://localhost/") }, NullLogger<TreeService>.Instance);

    [Fact]
    public async Task Loads_the_tree_and_art_once()
    {
        var files = new FixtureFiles();
        var service = Service(files);

        var tree = await service.GetAsync();
        Assert.Same(tree, await service.GetAsync());
        Assert.NotNull(await service.GetArtAsync());
        await service.GetArtAsync();

        Assert.Single(files.Requested, "data/tree.json");
        Assert.Single(files.Requested, $"{TreeService.AssetBase}skills.json");
    }

    [Fact]
    public async Task Missing_art_falls_back_to_plain_shapes()
    {
        var files = new FixtureFiles();
        files.Fail($"{TreeService.AssetBase}frame.json");
        Assert.Null(await Service(files).GetArtAsync());
    }

    [Fact]
    public async Task A_missing_tree_is_an_error()
    {
        var files = new FixtureFiles();
        files.Fail("data/tree.json");
        await Assert.ThrowsAsync<HttpRequestException>(() => Service(files).GetAsync());
    }
}
