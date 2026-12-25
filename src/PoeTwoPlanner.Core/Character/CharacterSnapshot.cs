namespace PoeTwoPlanner.Core.Character;

/// <summary>
/// The passives a character has right now, from whatever source (tree link, API response).
/// Sources only produce this; comparing it with a plan does not care where it came from.
/// </summary>
public sealed record CharacterSnapshot(
    int ClassIndex,
    string? AscendancyId,
    IReadOnlySet<int> Nodes,
    // Weapon set (1 or 2) of nodes that belong to one; nodes in neither set are absent.
    IReadOnlyDictionary<int, int> WeaponSets,
    // Where it came from, for display ("tree link", "character JSON: Name").
    string Source,
    // Node hashes the tree data does not know (other game version).
    IReadOnlyList<int> UnknownNodes);

public sealed class CharacterImportException(string message, Exception? inner = null) : Exception(message, inner);
