namespace CoreHr.Contracts.Employees;

/// <param name="Kind">"assignment" for a position, department or manager, or "termination" for a leaving.</param>
/// <param name="Reason">The reason of a termination; null for an assignment.</param>
public sealed record EmployeeHistoryEntry(
    DateOnly EffectiveFrom,
    string PositionName,
    string DepartmentPath,
    string? ManagerName,
    string Kind = EmployeeHistoryEntry.AssignmentKind,
    string? Reason = null)
{
    public const string AssignmentKind = "assignment";
    public const string TerminationKind = "termination";
}
