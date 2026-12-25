using System.Text.Json;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Character;

/// <summary>
/// Reads a character from the official API (GET https://api.pathofexile.com/character/poe2/&lt;name&gt;, scope
/// account:characters), either the whole response ({"character": {...}}) or the character object itself.
/// Uses: class (base class or ascendancy name), passives.hashes, passives.specialisations (set1..set3).
/// </summary>
public static class CharacterJsonReader
{
    public static CharacterSnapshot Read(string json, PassiveTree tree)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException ex)
        {
            throw new CharacterImportException($"Not valid JSON: {ex.Message}", ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("character", out var wrapped)) root = wrapped;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("passives", out var passives) || passives.ValueKind != JsonValueKind.Object)
                throw new CharacterImportException("This JSON has no \"passives\"; expected a character from the PoE API.");

            var className = root.TryGetProperty("class", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            var (classIndex, ascendancyId) = ResolveClass(tree, className);

            var nodes = new HashSet<int>();
            var unknown = new List<int>();
            var weaponSets = new Dictionary<int, int>();
            void AddNode(int hash)
            {
                if (tree.TryGet(hash, out _)) nodes.Add(hash);
                else if (!unknown.Contains(hash)) unknown.Add(hash);
            }

            foreach (var hash in Ints(passives, "hashes")) AddNode(hash);

            // Weapon-set specific passives: keys "set1", "set2", "set3".
            if (passives.TryGetProperty("specialisations", out var specs) && specs.ValueKind == JsonValueKind.Object)
            {
                foreach (var set in specs.EnumerateObject())
                {
                    if (!set.Name.StartsWith("set", StringComparison.Ordinal) || !int.TryParse(set.Name[3..], out var ws)) continue;
                    foreach (var hash in Ints(specs, set.Name))
                    {
                        AddNode(hash);
                        if (ws is 1 or 2 && nodes.Contains(hash)) weaponSets[hash] = ws;
                    }
                }
            }

            var name = root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            return new CharacterSnapshot(classIndex, ascendancyId, nodes, weaponSets,
                name is null ? "character JSON" : $"character JSON: {name}", unknown);
        }
    }

    private static (int ClassIndex, string? AscendancyId) ResolveClass(PassiveTree tree, string? className)
    {
        if (string.IsNullOrWhiteSpace(className)) throw new CharacterImportException("The character has no class.");
        var asc = tree.Ascendancies.Values.FirstOrDefault(a => string.Equals(a.Name, className, StringComparison.OrdinalIgnoreCase));
        if (asc is not null) return (asc.ClassIndex, asc.Id);
        // An ascendancy this tree cannot plan still names the class; compare without the ascendancy.
        var variant = tree.UnplannableAscendancies.Values.FirstOrDefault(a => string.Equals(a.Name, className, StringComparison.OrdinalIgnoreCase));
        if (variant is not null) return (variant.ClassIndex, null);
        var cls = tree.Classes.FirstOrDefault(x => string.Equals(x.Name, className, StringComparison.OrdinalIgnoreCase));
        if (cls is not null) return (cls.Index, null);
        throw new CharacterImportException($"Unknown class \"{className}\".");
    }

    private static IEnumerable<int> Ints(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var arr) || arr.ValueKind != JsonValueKind.Array) yield break;
        foreach (var e in arr.EnumerateArray())
            if (e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var v)) yield return v;
    }
}
