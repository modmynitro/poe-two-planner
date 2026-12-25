using PoeTwoPlanner.Core.Character;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Core.Planning;

/// <summary>Differences between a plan and a character's current passives.</summary>
public sealed record PlanComparison(
    // In the plan but not taken yet, in the order to take them (closest to what the character has first).
    IReadOnlyList<int> Missing,
    // Taken on the character but not in the plan (to refund).
    IReadOnlyList<int> Extra,
    // In both.
    IReadOnlyList<int> Shared,
    // In both, but in a different weapon set.
    IReadOnlyList<int> WeaponSetDiffers,
    bool ClassMatches,
    bool AscendancyMatches)
{
    public bool IsInSync => Missing.Count == 0 && Extra.Count == 0 && WeaponSetDiffers.Count == 0;

    public static PlanComparison Compare(Allocation plan, CharacterSnapshot character, IReadOnlyDictionary<int, int> planWeaponSets)
    {
        var tree = plan.Tree;
        bool Counts(int s) => tree.TryGet(s, out var n)
                              && n.Kind is not (NodeKind.ClassStart or NodeKind.AscendancyStart)
                              && !n.IsDetached;

        var planned = plan.Allocated.Where(Counts).ToHashSet();
        var taken = character.Nodes.Where(Counts).ToHashSet();

        var shared = planned.Where(taken.Contains).ToList();
        var extra = taken.Where(s => !planned.Contains(s)).ToList();
        var missing = NextSteps(plan, planned, taken);
        var weaponSetDiffers = shared
            .Where(s => planWeaponSets.GetValueOrDefault(s) != character.WeaponSets.GetValueOrDefault(s))
            .ToList();

        return new PlanComparison(
            missing,
            Order(tree, extra),
            Order(tree, shared),
            Order(tree, weaponSetDiffers),
            character.ClassIndex == plan.ClassIndex,
            character.AscendancyId == plan.AscendancyId);
    }

    /// <summary>
    /// Missing plan nodes in breadth-first order through the plan, starting from the start nodes and everything the
    /// character already shares with the plan. Each step is then adjacent to something already taken.
    /// </summary>
    private static List<int> NextSteps(Allocation plan, HashSet<int> planned, HashSet<int> taken)
    {
        var tree = plan.Tree;
        var visited = new HashSet<int>();
        var queue = new Queue<int>();
        foreach (var root in new int?[] { plan.StartNode, plan.AscendancyStartNode }.OfType<int>()
                     .Concat(planned.Where(taken.Contains)))
        {
            if (visited.Add(root)) queue.Enqueue(root);
        }

        var steps = new List<int>();
        while (queue.Count > 0)
        {
            foreach (var next in tree[queue.Dequeue()].Neighbors)
            {
                if (!planned.Contains(next) || !visited.Add(next)) continue;
                if (!taken.Contains(next)) steps.Add(next);
                queue.Enqueue(next);
            }
        }

        // Plan nodes not connected to anything (e.g. from an imported plan) go last.
        steps.AddRange(Order(tree, planned.Where(s => !taken.Contains(s) && !visited.Contains(s))));
        return steps;
    }

    // Stable display order: main tree before ascendancy, then by name.
    private static List<int> Order(PassiveTree tree, IEnumerable<int> skills) =>
        skills.OrderBy(s => tree[s].IsAscendancy).ThenBy(s => tree[s].Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s).ToList();
}
