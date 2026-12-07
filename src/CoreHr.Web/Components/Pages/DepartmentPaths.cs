using CoreHr.Contracts.Departments;

namespace CoreHr.Web.Components.Pages;

/// <summary>
/// Names each department with its parents, because a name is unique only among siblings. The order is the tree:
/// each department followed by its subdepartments, keeping the order the API gives to siblings.
/// </summary>
internal static class DepartmentPaths
{
    public static IReadOnlyList<(Guid Id, string Path)> From(IReadOnlyList<DepartmentResponse> departments)
    {
        var children = departments.ToLookup(department => department.ParentId);
        var paths = new List<(Guid Id, string Path)>(departments.Count);
        Add(null, string.Empty);

        return paths;

        void Add(Guid? parentId, string prefix)
        {
            foreach (var department in children[parentId])
            {
                var path = prefix + department.Name;
                paths.Add((department.Id, path));
                Add(department.Id, path + " / ");
            }
        }
    }
}
