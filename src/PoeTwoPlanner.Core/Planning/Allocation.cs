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

        foreach (var s in _allocated.Where(s => Tree[s].IsAscendancy).ToList()) Remove(s);

        AscendancyId = ascendancyId;
        AscendancyStartNode = ascendancyId is null ? null : Tree.AscendancyStart(ascendancyId)?.Skill;
        if (AscendancyStartNode is { } start) Add(start);
        Version++;
    }

    /// <summary>Whether the node can ever be taken by this character.</summary>
    public bool IsSelectable(int skill)
    {
        if (!Tree.TryGet(skill, out var n)) return false;
        if (n.IsClassStart) return skill == StartNode;
        if (n.IsAscendancy) return n.AscendancyId == AscendancyId;
        return true;
    }

    /// <summary>Nodes that would be allocated to reach <paramref name="target"/>, target last. Empty if allocated or unreachable.</summary>
    public IReadOnlyList<int> PathTo(int target)
    {
        if (_allocated.Contains(target) || !IsSelectable(target)) return [];
        var node = Tree[target];
        if (node.IsDetached) return [target];

        // Multi-source BFS from every allocated node in the same graph.
        var previous = new Dictionary<int, int>();
        var queue = new Queue<int>();
        foreach (var s in _allocated)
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
                if (previous.ContainsKey(next) || !IsSelectable(next)) continue;
                previous[next] = current;
                queue.Enqueue(next);
            }
        }

        if (!previous.ContainsKey(target)) return [];
        var path = new List<int>();
        for (var at = target; at != -1 && !_allocated.Contains(at); at = previous[at]) path.Add(at);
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

    private HashSet<int> ConnectedToRoots(int? without)
    {
        var reached = new HashSet<int>();
        var queue = new Queue<int>();
        foreach (var s in _allocated)
        {
            if (s == StartNode || s == AscendancyStartNode || (Tree[s].IsDetached && s != without))
            {
                reached.Add(s);
                queue.Enqueue(s);
            }
        }

        while (queue.Count > 0)
        {
            foreach (var next in Tree[queue.Dequeue()].Neighbors)
            {
                if (next == without || !_allocated.Contains(next) || !reached.Add(next)) continue;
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
