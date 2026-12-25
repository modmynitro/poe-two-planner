namespace PoeTwoPlanner.Core.Tree;

public enum NodeKind
{
    Small,
    Notable,
    Keystone,
    JewelSocket,
    Mastery,
    ClassStart,
    AscendancyStart,
}

public sealed class PassiveNode
{
    /// <summary>Numeric skill id (key in data.json).</summary>
    public required int Skill { get; init; }

    /// <summary>String id used by .build files, e.g. "attributes84".</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>Icon art path, e.g. "Art/2DArt/SkillIcons/passives/damage.png"; empty if none.</summary>
    public string Icon { get; init; } = "";

    public required IReadOnlyList<string> Stats { get; init; }
    public required double X { get; init; }
    public required double Y { get; init; }
    public required NodeKind Kind { get; init; }
    public string? AscendancyId { get; init; }

    /// <summary>Node that only exists with this ascendancy (e.g. Oracle's main-tree nodes).</summary>
    public string? RequiredAscendancyId { get; init; }

    /// <summary>The node can only be allocated while one of these nodes is allocated.</summary>
    public IReadOnlyList<int> UnlockedBy { get; init; } = [];

    /// <summary>Class indices (into <see cref="PassiveTree.Classes"/>) that start at this node.</summary>
    public IReadOnlyList<int> ClassStartIndices { get; init; } = [];

    /// <summary>Granted by quests; not connected and not paid for with points.</summary>
    public bool IsFree { get; init; }

    public bool IsAttribute { get; init; }
    public bool IsMultipleChoice { get; init; }
    public bool IsMultipleChoiceOption { get; init; }

    /// <summary>Undirected neighbours; never crosses between the main tree and an ascendancy.</summary>
    public IReadOnlyList<int> Neighbors { get; internal set; } = [];

    public bool IsAscendancy => AscendancyId is not null;
    public bool IsClassStart => ClassStartIndices.Count > 0;

    /// <summary>Quest rewards and special sockets: not connected to anything, so not part of the drawn tree.</summary>
    public bool IsDetached => Neighbors.Count == 0 && !IsClassStart;

    public override string ToString() => $"{Skill} {Id} ({Name})";
}

/// <summary>An edge to draw. When <see cref="Arc"/> is set the edge follows an orbit around that centre.</summary>
public sealed record PassiveEdge(int From, int To, ArcCenter? Arc);

public readonly record struct ArcCenter(double X, double Y);

public sealed record PassiveClass(int Index, string Name, IReadOnlyList<Ascendancy> Ascendancies);

/// <param name="Slot">1-based position in the class's ascendancy list in the tree data, as used by tree links.</param>
public sealed record Ascendancy(string Id, string Name, int ClassIndex, int Slot);

public sealed class PassiveTree
{
    private readonly Dictionary<int, PassiveNode> _bySkill;
    private readonly Dictionary<string, PassiveNode> _byId;
    private readonly Dictionary<(int, int), PassiveEdge> _edgeLookup;

    internal PassiveTree(
        IReadOnlyList<PassiveClass> classes,
        Dictionary<int, PassiveNode> nodes,
        IReadOnlyList<PassiveEdge> edges,
        (double MinX, double MinY, double MaxX, double MaxY) bounds,
        IEnumerable<Ascendancy>? unplannable = null)
    {
        Classes = classes;
        _bySkill = nodes;
        _byId = nodes.Values.ToDictionary(n => n.Id, StringComparer.Ordinal);
        Edges = edges;
        _edgeLookup = new Dictionary<(int, int), PassiveEdge>();
        foreach (var e in edges)
        {
            _edgeLookup[(e.From, e.To)] = e;
            _edgeLookup[(e.To, e.From)] = e;
        }
        Bounds = bounds;
        Ascendancies = classes.SelectMany(c => c.Ascendancies).ToDictionary(a => a.Id, StringComparer.Ordinal);
        UnplannableAscendancies = (unplannable ?? []).ToDictionary(a => a.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<PassiveClass> Classes { get; }
    public IReadOnlyDictionary<string, Ascendancy> Ascendancies { get; }

    /// <summary>
    /// Ascendancies the game names but whose passives are not in this tree data (e.g. Abyssal Lich). They are not
    /// offered for planning, but still tell which class a build or character belongs to.
    /// </summary>
    public IReadOnlyDictionary<string, Ascendancy> UnplannableAscendancies { get; }
    public IReadOnlyCollection<PassiveNode> Nodes => _bySkill.Values;
    public IReadOnlyList<PassiveEdge> Edges { get; }
    public (double MinX, double MinY, double MaxX, double MaxY) Bounds { get; }

    public PassiveNode this[int skill] => _bySkill[skill];

    public bool TryGet(int skill, out PassiveNode node) => _bySkill.TryGetValue(skill, out node!);

    public bool TryGetById(string id, out PassiveNode node) => _byId.TryGetValue(id, out node!);

    public PassiveEdge? FindEdge(int a, int b) => _edgeLookup.GetValueOrDefault((a, b));

    /// <summary>The node where the given class starts.</summary>
    public PassiveNode ClassStart(int classIndex) =>
        _bySkill.Values.First(n => n.ClassStartIndices.Contains(classIndex));

    /// <summary>The start node of an ascendancy, if the tree has one for it.</summary>
    public PassiveNode? AscendancyStart(string ascendancyId) =>
        _bySkill.Values.FirstOrDefault(n => n.Kind == NodeKind.AscendancyStart && n.AscendancyId == ascendancyId);
}
