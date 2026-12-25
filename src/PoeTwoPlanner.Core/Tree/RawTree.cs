using System.Text.Json.Serialization;

namespace PoeTwoPlanner.Core.Tree;

// DTOs mirroring GGG's poe2-skilltree-export data.json. Only the fields the planner uses are mapped.

internal sealed class RawTree
{
    public List<RawClass> Classes { get; set; } = [];
    public Dictionary<string, RawNode> Nodes { get; set; } = [];

    [JsonPropertyName("min_x")] public double MinX { get; set; }
    [JsonPropertyName("min_y")] public double MinY { get; set; }
    [JsonPropertyName("max_x")] public double MaxX { get; set; }
    [JsonPropertyName("max_y")] public double MaxY { get; set; }
}

internal sealed class RawClass
{
    public string Name { get; set; } = "";
    public List<RawAscendancy> Ascendancies { get; set; } = [];
}

internal sealed class RawAscendancy
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
}

internal sealed class RawNode
{
    public string? Id { get; set; }
    public int Skill { get; set; }
    public string? Name { get; set; }
    public string? Icon { get; set; }
    public List<string>? Stats { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }
    public bool IsNotable { get; set; }
    public bool IsKeystone { get; set; }
    public bool IsJewelSocket { get; set; }
    public bool IsMastery { get; set; }
    public bool IsFree { get; set; }
    public bool IsGenericAttribute { get; set; }
    public bool IsAscendancyStart { get; set; }
    public bool IsMultipleChoice { get; set; }
    public bool IsMultipleChoiceOption { get; set; }
    public string? AscendancyId { get; set; }
    public List<int>? ClassStartIndex { get; set; }
    public List<string>? Out { get; set; }
    public List<string>? In { get; set; }
    public List<RawConnection>? Connections { get; set; }
    public RawUnlockConstraint? UnlockConstraint { get; set; }
}

internal sealed class RawUnlockConstraint
{
    public string? Ascendancy { get; set; }
    public List<int>? Nodes { get; set; }
}

internal sealed class RawConnection
{
    public string To { get; set; } = "";
    public int Orbit { get; set; }
    public double? OrbitX { get; set; }
    public double? OrbitY { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RawTree))]
internal sealed partial class RawTreeJsonContext : JsonSerializerContext;
