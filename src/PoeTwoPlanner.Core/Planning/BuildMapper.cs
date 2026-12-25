using PoeTwoPlanner.Core.Build;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Planning;

public sealed record ImportResult(
    Allocation Allocation,
    BuildFile Build,
    // Passive ids the tree does not know (other tree version, typo). Kept on export.
    IReadOnlyList<string> UnknownIds,
    // Known passives that could not be allocated for this class/ascendancy.
    IReadOnlyList<string> UnselectableIds,
    // Whether the class was guessed rather than read from the ascendancy.
    bool ClassGuessed);

public static class BuildMapper
{
    public static ImportResult Import(PassiveTree tree, BuildFile build)
    {
        var passiveIds = (build.Passives ?? []).Select(p => p.Id).ToList();

        string? ascendancyId = null;
        int classIndex;
        var guessed = false;
        if (build.Ascendancy is { } a && tree.Ascendancies.TryGetValue(a, out var asc))
        {
            ascendancyId = asc.Id;
            classIndex = asc.ClassIndex;
        }
        else
        {
            classIndex = GuessClass(tree, passiveIds);
            guessed = true;
        }

        var allocation = new Allocation(tree, classIndex, ascendancyId);
        var unknown = new List<string>();
        var unselectable = new List<string>();
        var skills = new List<int>();
        foreach (var id in passiveIds)
        {
            if (!tree.TryGetById(id, out var node)) unknown.Add(id);
            else if (!allocation.IsSelectable(node.Skill)) unselectable.Add(id);
            else skills.Add(node.Skill);
        }
        allocation.AllocateUnchecked(skills);

        return new ImportResult(allocation, build, unknown, unselectable, guessed);
    }

    /// <summary>
    /// Builds a .build from the allocation. Passives that came from <paramref name="original"/> keep their entry
    /// (level range, weapon set, text) and position; unknown ids are kept; new nodes are appended as plain ids.
    /// All other fields of the original are carried over unchanged.
    /// </summary>
    public static BuildFile Export(Allocation allocation, BuildFile? original)
    {
        var tree = allocation.Tree;
        var build = original is null ? new BuildFile { Name = "New build" } : BuildSerializer.Clone(original);
        build.Ascendancy = allocation.AscendancyId;

        var passives = new List<BuildPassive>();
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in build.Passives ?? [])
        {
            var keep = !tree.TryGetById(p.Id, out var node) || allocation.IsAllocated(node.Skill);
            if (keep && written.Add(p.Id)) passives.Add(p);
        }

        foreach (var skill in allocation.Order)
        {
            if (skill == allocation.StartNode || skill == allocation.AscendancyStartNode) continue;
            var id = tree[skill].Id;
            if (written.Add(id)) passives.Add(new BuildPassive { Id = id });
        }

        build.Passives = passives;
        return build;
    }

    // Weapon set per allocated node, for nodes the build assigns to set 1 or 2.
    public static IReadOnlyDictionary<int, int> WeaponSets(PassiveTree tree, BuildFile? build)
    {
        var result = new Dictionary<int, int>();
        foreach (var p in build?.Passives ?? [])
            if (p.WeaponSet is > 0 and var ws && tree.TryGetById(p.Id, out var node))
                result[node.Skill] = ws;
        return result;
    }

    private static int GuessClass(PassiveTree tree, IReadOnlyList<string> passiveIds)
    {
        var nodes = passiveIds.Select(id => tree.TryGetById(id, out var n) ? n : null).OfType<PassiveNode>().ToList();

        // An ascendancy node names its ascendancy, and so its class.
        var ascNode = nodes.FirstOrDefault(n => n.AscendancyId is not null && tree.Ascendancies.ContainsKey(n.AscendancyId));
        if (ascNode is not null) return tree.Ascendancies[ascNode.AscendancyId!].ClassIndex;

        // Otherwise use the start node that the plan's nodes touch (a start is shared by two classes; take the first).
        var allocated = nodes.Select(n => n.Skill).ToHashSet();
        var start = tree.Nodes.Where(n => n.IsClassStart)
            .OrderByDescending(n => allocated.Contains(n.Skill))
            .ThenByDescending(n => n.Neighbors.Count(allocated.Contains))
            .First();
        return start.ClassStartIndices[0];
    }
}
