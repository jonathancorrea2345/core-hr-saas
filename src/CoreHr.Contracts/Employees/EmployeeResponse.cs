namespace CoreHr.Contracts.Employees;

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
    DateOnly? TerminatedOn = null);
