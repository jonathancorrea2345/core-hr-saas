namespace CoreHr.Contracts.Employees;

/// <summary>The data of an employee as sent. Everything is optional here so a missing field can be named.</summary>
public sealed record EmployeeRequest(
    string? FirstName,
    string? LastName,
    Guid? DocumentTypeId,
    string? DocumentNumber,
    string? WorkEmail,
    DateOnly? HireDate,
    Guid? PositionId,
    Guid? DepartmentId,
    string? Phone = null,
    string? PersonalEmail = null,
    string? Address = null);
