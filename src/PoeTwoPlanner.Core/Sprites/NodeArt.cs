using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Sprites;

/// <summary>One sprite to draw for a node: which sheet frame, and its size in tree units.</summary>
public readonly record struct ArtPiece(string Key, SpriteRect Rect, double Width, double Height);

/// <summary>
/// Picks the in-game icon and frame sprites for a passive node, allocated or not.
/// Icons come from skills.json (active) and skills-disabled.json (inactive); frames from frame.json.
/// </summary>
public sealed class NodeArt(SpriteSheet activeIcons, SpriteSheet inactiveIcons, SpriteSheet frames)
{
    // Ascendancy frames are larger than main-tree ones; scale icons to fill them the way the game does.
    private const double AscendancyNormalIconScale = 1.5;
    private const double AscendancyNotableIconScale = 1.35;

    public SpriteSheet ActiveIcons { get; } = activeIcons;
    public SpriteSheet InactiveIcons { get; } = inactiveIcons;
    public SpriteSheet Frames { get; } = frames;

    public ArtPiece? Icon(PassiveNode node, bool allocated)
    {
        if (string.IsNullOrEmpty(node.Icon)) return null;
        if (node.Kind is NodeKind.ClassStart or NodeKind.AscendancyStart or NodeKind.JewelSocket or NodeKind.Mastery)
            return null;

        var sheet = allocated ? ActiveIcons : InactiveIcons;
        var state = allocated ? "Active" : "Inactive";
        var preferred = node.Kind switch
        {
            NodeKind.Keystone => "keystone",
            NodeKind.Notable => "notable",
            _ => "normal",
        };

        foreach (var prefix in new[] { preferred, "normal", "notable", "keystone" })
        {
            var key = $"{prefix}{state}:{node.Icon}";
            if (!sheet.TryGet(key, out var rect)) continue;
            var scale = 1 / sheet.Scale * (!node.IsAscendancy ? 1
                : node.Kind == NodeKind.Notable ? AscendancyNotableIconScale
                : AscendancyNormalIconScale);
            return new ArtPiece(key, rect, rect.W * scale, rect.H * scale);
        }
        return null;
    }

    public ArtPiece? Frame(PassiveNode node, bool allocated)
    {
        var state = allocated ? "Allocated" : "Unallocated";
        var name = node switch
        {
            { Kind: NodeKind.ClassStart or NodeKind.Mastery } => null,
            { Kind: NodeKind.AscendancyStart } => "AscendancyStartNode",
            { IsAscendancy: true, IsMultipleChoice: true } => $"AscendancyFrameMultichoice{state}",
            { IsAscendancy: true, Kind: NodeKind.Notable } => $"AscendancyFrameNotable{state}",
            { IsAscendancy: true } => $"AscendancyFrameNormal{state}",
            { Kind: NodeKind.Keystone } => $"KeystoneFrame{state}",
            { Kind: NodeKind.JewelSocket } => $"JewelFrame{state}",
            { Kind: NodeKind.Notable } => $"NotableFrame{state}",
            _ => allocated ? "PSSkillFrameActive" : "PSSkillFrame",
        };
        if (name is null || !Frames.TryGet($"frame:{name}", out var rect)) return null;
        var scale = 1 / Frames.Scale;
        return new ArtPiece($"frame:{name}", rect, rect.W * scale, rect.H * scale);
    }
}
