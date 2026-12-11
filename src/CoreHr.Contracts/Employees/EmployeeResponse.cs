namespace CoreHr.Contracts.Employees;

/// <summary>An employee. <paramref name="HasPhoto"/> is only told by the own record (<c>/me</c>); elsewhere it is <see langword="false"/>.</summary>
public sealed record EmployeeResponse(
    Guid Id,
    string FirstName,
    string LastName,
    Guid DocumentTypeId,
    string DocumentNumber,
    string WorkEmail,
    DateOnly HireDate,
    Guid? PositionId,
    Guid? DepartmentId,
    string? Phone,
    string? PersonalEmail,
    string? Address,
    int Version,
    string? ManagerEmail = null,
    string? ManagerName = null,
    DateOnly Today = default,
    DateOnly? TerminatedOn = null,
    bool HasPhoto = false,
    bool IsAnonymized = false);
