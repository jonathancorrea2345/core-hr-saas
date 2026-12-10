namespace CoreHr.Domain;

/// <summary>
/// The rule that keeps a company's departments, and its reporting lines, a tree: nothing is its own ancestor.
/// </summary>
public static class Hierarchy
{
    /// <summary>
    /// Whether putting <paramref name="nodeId"/> under <paramref name="newParentId"/> would close a cycle,
    /// which happens when the new parent is the node itself or one of its descendants.
    /// <paramref name="parentOf"/> answers the parent of any node, or null for a root.
    /// </summary>
    public static bool WouldCreateCycle(Guid nodeId, Guid? newParentId, Func<Guid, Guid?> parentOf)
    {
        var visited = new HashSet<Guid>();

        for (var current = newParentId; current is { } id; current = parentOf(id))
        {
            // Reaching the node means it would sit under itself. Seeing an id twice means the data already loops
            // by itself, and walking on would never end, so that also counts as a cycle.
            if (id == nodeId || !visited.Add(id))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether following the parents of <paramref name="nodeId"/> leads back to it. A node that only hangs under a
    /// loop is not part of it.
    /// </summary>
    public static bool IsInCycle(Guid nodeId, Func<Guid, Guid?> parentOf)
    {
        var visited = new HashSet<Guid>();

        for (var current = parentOf(nodeId); current is { } id && visited.Add(id); current = parentOf(id))
        {
            if (id == nodeId)
            {
                return true;
            }
        }

        return false;
    }
}
