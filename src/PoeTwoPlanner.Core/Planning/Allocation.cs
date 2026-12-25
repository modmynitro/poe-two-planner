using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Planning;

/// <summary>
/// The allocated passives of one character: a class start, an optional ascendancy, and the nodes taken.
/// The main tree and the ascendancy are separate graphs, each rooted at its start node.
/// </summary>
public sealed class Allocation
{
    private readonly HashSet<int> _allocated = [];
    private readonly List<int> _order = [];

    public Allocation(PassiveTree tree, int classIndex, string? ascendancyId = null)
    {
        Tree = tree;
        ClassIndex = classIndex;
        StartNode = tree.ClassStart(classIndex).Skill;
        Add(StartNode);
        SetAscendancy(ascendancyId);
    }

    public PassiveTree Tree { get; }
    public int ClassIndex { get; }
    public int StartNode { get; }
    public string? AscendancyId { get; private set; }
    public int? AscendancyStartNode { get; private set; }

    /// <summary>Bumped on every change; lets the UI skip re-rendering when nothing changed.</summary>
    public int Version { get; private set; }

    public IReadOnlySet<int> Allocated => _allocated;

    /// <summary>Allocated nodes in the order they were taken.</summary>
    public IReadOnlyList<int> Order => _order;

    public bool IsAllocated(int skill) => _allocated.Contains(skill);

    /// <summary>Points spent on the main tree (class start and free nodes cost nothing).</summary>
    public int MainPoints => _allocated.Count(s => Tree[s] is { IsAscendancy: false, IsClassStart: false, IsFree: false });

    /// <summary>Points spent in the ascendancy (its start costs nothing).</summary>
    public int AscendancyPoints => _allocated.Count(s => Tree[s] is { IsAscendancy: true, Kind: not NodeKind.AscendancyStart, IsFree: false });

    /// <summary>Switches ascendancy, dropping the nodes of the previous one.</summary>
    public void SetAscendancy(string? ascendancyId)
    {
        if (ascendancyId is not null && Tree.Ascendancies.TryGetValue(ascendancyId, out var asc) && asc.ClassIndex != ClassIndex)
            throw new ArgumentException($"Ascendancy {ascendancyId} does not belong to {Tree.Classes[ClassIndex].Name}.");

        var disconnectedBefore = Disconnected().ToHashSet();
        foreach (var s in _allocated.Where(s => Tree[s].IsAscendancy || Tree[s].RequiredAscendancyId is not null).ToList())
            Remove(s);

        AscendancyId = ascendancyId;
        AscendancyStartNode = ascendancyId is null ? null : Tree.AscendancyStart(ascendancyId)?.Skill;
        if (AscendancyStartNode is { } start) Add(start);

        // Drop what only hung on the removed nodes (e.g. paths through Oracle-only nodes).
        foreach (var s in Disconnected().Where(s => !disconnectedBefore.Contains(s))) Remove(s);
        Version++;
    }

    /// <summary>Whether the node can ever be taken by this character.</summary>
    public bool IsSelectable(int skill)
    {
        if (!Tree.TryGet(skill, out var n) || n.Kind == NodeKind.Mastery) return false;
        if (n.IsClassStart) return skill == StartNode;
        if (n.RequiredAscendancyId is not null && n.RequiredAscendancyId != AscendancyId) return false;
        if (n.IsAscendancy) return n.AscendancyId == AscendancyId;
        return true;
    }

    /// <summary>Nodes that would be allocated to reach <paramref name="target"/>, target last. Empty if allocated or unreachable.</summary>
    public IReadOnlyList<int> PathTo(int target)
    {
        if (_allocated.Contains(target) || !IsSelectable(target) || !IsUnlocked(target, _allocated)) return [];
        var node = Tree[target];
        if (node.IsDetached) return [target];

        // Multi-source BFS from the allocated nodes in the same graph that connect to the start, so a new path always
        // reaches the start. Disconnected allocated nodes (from an imported plan) may be passed through for free.
        var previous = new Dictionary<int, int>();
        var queue = new Queue<int>();
        foreach (var s in ConnectedToRoots(without: null))
        {
            if (Tree[s].IsAscendancy != node.IsAscendancy || Tree[s].IsDetached) continue;
            previous[s] = -1;
            queue.Enqueue(s);
        }

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == target) break;
            foreach (var next in Tree[current].Neighbors)
            {
                if (previous.ContainsKey(next) || !IsSelectable(next) || !IsUnlocked(next, _allocated)) continue;
                previous[next] = current;
                queue.Enqueue(next);
            }
        }

        if (!previous.ContainsKey(target)) return [];
        var path = new List<int>();
        for (var at = target; at != -1; at = previous[at])
            if (!_allocated.Contains(at)) path.Add(at);
        path.Reverse();
        return path;
    }

    /// <summary>Nodes that would be deallocated when removing <paramref name="target"/>: itself plus everything cut off by it.</summary>
    public IReadOnlyList<int> RemovalFor(int target)
    {
        if (!_allocated.Contains(target) || target == StartNode || target == AscendancyStartNode) return [];
        var keep = ConnectedToRoots(without: target);
        return _order.Where(s => !keep.Contains(s)).ToList();
    }

    /// <summary>Allocates the shortest path to the node, or deallocates it and everything depending on it.</summary>
    public IReadOnlyList<int> Toggle(int skill)
    {
        if (_allocated.Contains(skill))
        {
            var removal = RemovalFor(skill);
            foreach (var s in removal) Remove(s);
            if (removal.Count > 0) Version++;
            return removal;
        }

        var path = PathTo(skill);
        foreach (var s in path) Add(s);
        if (path.Count > 0) Version++;
        return path;
    }

    /// <summary>Allocates nodes as given, without pathing (used when importing a plan).</summary>
    public void AllocateUnchecked(IEnumerable<int> skills)
    {
        foreach (var s in skills)
            if (IsSelectable(s)) Add(s);
        Version++;
    }

    /// <summary>Allocated nodes that are not connected to their start node (e.g. from an imported plan).</summary>
    public IReadOnlyList<int> Disconnected()
    {
        var keep = ConnectedToRoots(without: null);
        return _order.Where(s => !keep.Contains(s)).ToList();
    }

    public void Reset()
    {
        foreach (var s in _order.ToList())
            if (s != StartNode && s != AscendancyStartNode) Remove(s);
        Version++;
    }

    /// <summary>Whether a node's unlock requirement (another node that must be taken first) is met.</summary>
    private bool IsUnlocked(int skill, IReadOnlySet<int> taken) =>
        Tree[skill].UnlockedBy is not { Count: > 0 } required || required.Any(taken.Contains);

    private HashSet<int> ConnectedToRoots(int? without)
    {
        // Nodes whose unlocking node is lost are cut off too, which can cut off more; repeat until stable.
        var excluded = new HashSet<int>();
        if (without is { } w) excluded.Add(w);
        while (true)
        {
            var reached = Reach(excluded);
            var locked = reached.Where(s => !IsUnlocked(s, reached)).ToList();
            if (locked.Count == 0) return reached;
            excluded.UnionWith(locked);
        }
    }

    private HashSet<int> Reach(HashSet<int> excluded)
    {
        var reached = new HashSet<int>();
        var queue = new Queue<int>();
        foreach (var s in _allocated)
        {
            if (s == StartNode || s == AscendancyStartNode || (Tree[s].IsDetached && !excluded.Contains(s)))
            {
                reached.Add(s);
                queue.Enqueue(s);
            }
        }

        while (queue.Count > 0)
        {
            foreach (var next in Tree[queue.Dequeue()].Neighbors)
            {
                if (excluded.Contains(next) || !_allocated.Contains(next) || !reached.Add(next)) continue;
                queue.Enqueue(next);
            }
        }
        return reached;
    }

    private void Add(int skill)
    {
        if (_allocated.Add(skill)) _order.Add(skill);
    }

    private void Remove(int skill)
    {
        if (_allocated.Remove(skill)) _order.Remove(skill);
    }
}
