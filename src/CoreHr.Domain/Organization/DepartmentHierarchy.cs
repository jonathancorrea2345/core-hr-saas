namespace CoreHr.Domain.Organization;

/// <summary>The rule that keeps the departments of a company a tree: nothing is its own ancestor.</summary>
public static class DepartmentHierarchy
{
    /// <summary>
    /// Whether putting <paramref name="departmentId"/> under <paramref name="newParentId"/> would close a cycle,
    /// which happens when the new parent is the department itself or one of its descendants.
    /// <paramref name="parentOf"/> answers the parent of any department, or null for a root.
    /// </summary>
    public static bool WouldCreateCycle(Guid departmentId, Guid? newParentId, Func<Guid, Guid?> parentOf)
    {
        var visited = new HashSet<Guid>();

        for (var current = newParentId; current is { } id; current = parentOf(id))
        {
            // Reaching the department means it would sit under itself. Seeing an id twice means the data already
            // loops by itself, and walking on would never end, so that also counts as a cycle.
            if (id == departmentId || !visited.Add(id))
            {
                return true;
            }
        }

        return false;
    }
}
