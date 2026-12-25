using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Web.Services;

/// <summary>Loads the passive tree data once per app session.</summary>
public sealed class TreeService(HttpClient http)
{
    private Task<PassiveTree>? _tree;

    public Task<PassiveTree> GetAsync() => _tree ??= LoadAsync();

    private async Task<PassiveTree> LoadAsync()
    {
        await using var stream = await http.GetStreamAsync("data/tree.json");
        return await TreeLoader.LoadAsync(stream);
    }
}
