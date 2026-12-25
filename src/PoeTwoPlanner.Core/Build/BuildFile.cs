using System.Text.Json;
using System.Text.Json.Serialization;

namespace PoeTwoPlanner.Core.Build;

// The PoE2 in-game Build Planner format ("*.build", version 1, experimental), as documented at
// https://www.pathofexile.com/developer/docs/game. Mobalytics' "Build Planner Export" produces this format.
// Every type keeps unknown properties in ExtensionData so a file round-trips without losing data.

public sealed class BuildFile
{
    public string Name { get; set; } = "";
    public string? Author { get; set; }
    public string? Link { get; set; }
    public string? Description { get; set; }

    /// <summary>Ascendancy id, e.g. "Warrior1".</summary>
    public string? Ascendancy { get; set; }

    public List<BuildPassive>? Passives { get; set; }
    public List<BuildSkill>? Skills { get; set; }
    public List<BuildInventorySlot>? InventorySlots { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>Written as a plain id string when nothing but the id is set.</summary>
public interface IShortFormEntry
{
    string Id { get; set; }
    bool HasOnlyId { get; }
}

public sealed class BuildPassive : IShortFormEntry
{
    /// <summary>PassiveSkills id, e.g. "strength89".</summary>
    public string Id { get; set; } = "";

    /// <summary>A level or [from, to] level range; kept as raw JSON.</summary>
    public JsonElement? LevelInterval { get; set; }

    /// <summary>Weapon set 0–2.</summary>
    public int? WeaponSet { get; set; }

    public string? AdditionalText { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    [JsonIgnore]
    public bool HasOnlyId => LevelInterval is null && WeaponSet is null && AdditionalText is null
                             && (ExtensionData is null || ExtensionData.Count == 0);
}

public sealed class BuildSkill : IShortFormEntry
{
    /// <summary>BaseItemTypes id, e.g. "Metadata/Items/Gems/SkillGemEarthquake".</summary>
    public string Id { get; set; } = "";

    public JsonElement? LevelInterval { get; set; }
    public string? AdditionalText { get; set; }
    public List<BuildSupport>? SupportSkills { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    [JsonIgnore]
    public bool HasOnlyId => LevelInterval is null && AdditionalText is null && SupportSkills is null
                             && (ExtensionData is null || ExtensionData.Count == 0);
}

public sealed class BuildSupport : IShortFormEntry
{
    public string Id { get; set; } = "";
    public JsonElement? LevelInterval { get; set; }
    public string? AdditionalText { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    [JsonIgnore]
    public bool HasOnlyId => LevelInterval is null && AdditionalText is null
                             && (ExtensionData is null || ExtensionData.Count == 0);
}

public sealed class BuildInventorySlot
{
    /// <summary>Inventories id, e.g. "Weapon1", "BodyArmour1".</summary>
    public string InventoryId { get; set; } = "";

    public int? SlotX { get; set; }
    public int? SlotY { get; set; }
    public JsonElement? LevelInterval { get; set; }
    public string? UniqueName { get; set; }
    public string? AdditionalText { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}
