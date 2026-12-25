using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Character;

public static class CharacterInput
{
    /// <summary>Reads pasted text: a tree link/code, or character JSON from the PoE API.</summary>
    public static CharacterSnapshot Parse(string text, PassiveTree tree) =>
        text.TrimStart().StartsWith('{') ? CharacterJsonReader.Read(text, tree) : TreeLinkDecoder.Decode(text, tree);
}
