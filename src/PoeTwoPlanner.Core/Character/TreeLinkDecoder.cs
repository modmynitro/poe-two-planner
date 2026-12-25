using System.Buffers.Binary;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Character;

/// <summary>
/// Decodes a PoE2 passive tree link, e.g. https://pathofexile2.com/game/passive-skill-tree/AAAABwoA...
/// Format (https://www.pathofexile.com/developer/docs/reference, "Passive Skill Tree URLs", version 7):
/// base64url of big-endian uint32 version (7), uint8 class, uint8 ascendancy, uint16 count, then per node:
/// uint16 hash, uint16 flags, uint8 weapon set if flags bit 0, uint16 skill override if flags bit 1.
/// </summary>
public static class TreeLinkDecoder
{
    public const int SupportedVersion = 7;

    public static CharacterSnapshot Decode(string linkOrCode, PassiveTree tree)
    {
        var bytes = DecodeBase64(ExtractCode(linkOrCode));
        if (bytes.Length < 8) throw new CharacterImportException("The tree link is too short.");

        var span = bytes.AsSpan();
        var version = BinaryPrimitives.ReadUInt32BigEndian(span);
        if (version != SupportedVersion)
            throw new CharacterImportException($"Tree link version {version} is not supported (expected {SupportedVersion}, the PoE2 format).");

        int classIndex = span[4];
        int ascendancySlot = span[5] & 0b11;
        int count = BinaryPrimitives.ReadUInt16BigEndian(span[6..]);
        if (classIndex >= tree.Classes.Count)
            throw new CharacterImportException($"The tree link names class {classIndex}, which this tree version does not have.");

        var nodes = new HashSet<int>();
        var weaponSets = new Dictionary<int, int>();
        var unknown = new List<int>();
        var at = 8;
        for (var i = 0; i < count; i++)
        {
            if (at + 4 > span.Length) throw new CharacterImportException("The tree link is cut off.");
            int hash = BinaryPrimitives.ReadUInt16BigEndian(span[at..]);
            int flags = BinaryPrimitives.ReadUInt16BigEndian(span[(at + 2)..]);
            at += 4;
            int? weaponSet = null;
            if ((flags & 0b01) != 0)
            {
                if (at + 1 > span.Length) throw new CharacterImportException("The tree link is cut off.");
                weaponSet = span[at];
                at += 1;
            }
            if ((flags & 0b10) != 0)
            {
                // The skill override is the attribute choice (Str/Dex/Int) on attribute nodes; the plan doesn't store it.
                if (at + 2 > span.Length) throw new CharacterImportException("The tree link is cut off.");
                at += 2;
            }

            if (!tree.TryGet(hash, out _)) unknown.Add(hash);
            else
            {
                nodes.Add(hash);
                if (weaponSet is > 0 and var ws) weaponSets[hash] = ws;
            }
        }

        var ascendancy = ascendancySlot == 0
            ? null
            : tree.Classes[classIndex].Ascendancies.FirstOrDefault(a => a.Slot == ascendancySlot)?.Id;

        return new CharacterSnapshot(classIndex, ascendancy, nodes, weaponSets, "tree link", unknown);
    }

    /// <summary>Accepts a full link, a link with query/fragment, or the bare code.</summary>
    private static string ExtractCode(string input)
    {
        var text = input.Trim();
        if (text.Length == 0) throw new CharacterImportException("Paste a passive tree link.");
        if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            var last = uri.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault();
            if (string.IsNullOrEmpty(last)) throw new CharacterImportException("The link has no tree code at the end.");
            return Uri.UnescapeDataString(last);
        }
        return text;
    }

    private static byte[] DecodeBase64(string code)
    {
        var s = code.Replace('-', '+').Replace('_', '/').TrimEnd('=');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        try
        {
            return Convert.FromBase64String(s);
        }
        catch (FormatException ex)
        {
            throw new CharacterImportException("That is not a passive tree link.", ex);
        }
    }
}
