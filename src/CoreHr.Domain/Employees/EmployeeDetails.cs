namespace CoreHr.Domain.Employees;

/// <summary>The data of an employee as it was typed. <see cref="Employee"/> decides whether it is acceptable.</summary>
public sealed record EmployeeDetails(
    string? FirstName,
    string? LastName,
    Guid DocumentTypeId,
    string? DocumentNumber,
    string? WorkEmail,
    DateOnly? HireDate,
    Guid PositionId,
    Guid DepartmentId,
    string? Phone = null,
    string? PersonalEmail = null,
    string? Address = null,
    Guid? ManagerId = null);

/// <summary>The names by which a field of an employee is reported, in errors and in the audit.</summary>
public static class EmployeeFields
{
    public const string FirstName = "first_name";
    public const string LastName = "last_name";
    public const string DocumentType = "document_type";
    public const string DocumentNumber = "document_number";
    public const string WorkEmail = "work_email";
    public const string HireDate = "hire_date";
    public const string Position = "position";
    public const string Department = "department";
    public const string Phone = "phone";
    public const string PersonalEmail = "personal_email";
    public const string Address = "address";
    public const string Manager = "manager";
    public const string EffectiveFrom = "effective_from";
    public const string TerminatedOn = "terminated_on";
    public const string RehiredOn = "rehired_on";
    public const string Reason = "reason";
    public const string NewManager = "new_manager";
}

/// <summary>A field that changed. Personal data carries no values, so it never reaches a record that cannot be erased.</summary>
public sealed record EmployeeChange(string Field, string? OldValue = null, string? NewValue = null);
