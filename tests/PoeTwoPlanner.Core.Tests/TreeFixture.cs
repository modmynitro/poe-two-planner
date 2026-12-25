using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Tests;

public sealed class TreeFixture
{
    public PassiveTree Tree { get; } = TreeLoader.Load(File.ReadAllText(Fixtures.Path("tree.json")));

    public int Skill(string id) => Tree.TryGetById(id, out var n) ? n.Skill : throw new KeyNotFoundException(id);
}

public static class Fixtures
{
    public static string Path(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
    public static string Read(string name) => File.ReadAllText(Path(name));
}
