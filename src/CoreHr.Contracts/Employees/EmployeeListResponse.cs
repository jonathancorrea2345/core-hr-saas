namespace CoreHr.Contracts.Employees;

/// <summary>What a list of employees shows; the rest of the data is read one employee at a time.</summary>
public sealed record EmployeeSummary(
    Guid Id,
    string FirstName,
    string LastName,
    string WorkEmail,
    string PositionName,
    string DepartmentName,
    Guid DepartmentId);

/// <summary>One page of a search.</summary>
/// <param name="Total">How many employees match, in all the pages.</param>
public sealed record EmployeeListResponse(IReadOnlyList<EmployeeSummary> Items, int Total, int Page, int PageSize);
