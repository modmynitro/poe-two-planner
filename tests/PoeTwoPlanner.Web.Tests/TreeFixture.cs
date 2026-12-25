using PoeTwoPlanner.Core.Sprites;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Web.Tests;

public sealed class TreeFixture
{
    public PassiveTree Tree { get; } = TreeLoader.Load(Read("tree.json"));

    public NodeArt Art { get; } = new(
        SpriteSheet.Parse(Read("assets/skills.json")),
        SpriteSheet.Parse(Read("assets/skills-disabled.json")),
        SpriteSheet.Parse(Read("assets/frame.json")));

    public int Skill(string id) => Tree.TryGetById(id, out var n) ? n.Skill : throw new KeyNotFoundException(id);

    public int ClassIndex(string name) => Tree.Classes.Single(c => c.Name == name).Index;

    private static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}
