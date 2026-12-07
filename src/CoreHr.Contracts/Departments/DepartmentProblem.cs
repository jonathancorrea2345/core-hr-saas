namespace CoreHr.Contracts.Departments;

/// <summary>The titles of the conflicts the API answers, so a client can tell them apart without guessing at texts.</summary>
public static class DepartmentProblem
{
    public const string DuplicateNameTitle = "A department with this name already exists under the same parent.";

    public const string CycleTitle = "A department cannot be moved under itself or under one of its descendants.";

    public const string HasChildrenTitle = "A department with subdepartments cannot be deleted.";

    public const string InUseTitle = "A department with employees cannot be deleted.";

    public const string NotFoundTitle = "The department does not exist.";

    public const string ParentNotFoundTitle = "The parent department does not exist.";

    public const string InvalidNameTitle = "The name is required, has at most 100 characters and no control or invalid characters.";
}
