using System.Globalization;
using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Components.Pages;

/// <summary>What is typed in the employee form, as text, so a rejection can give it all back. The API validates it.</summary>
public sealed class EmployeeForm
{
    private const string DateFormat = "yyyy-MM-dd";

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public string? DocumentTypeId { get; set; }

    public string? DocumentNumber { get; set; }

    public string? WorkEmail { get; set; }

    public string? HireDate { get; set; }

    public string? PositionId { get; set; }

    public string? DepartmentId { get; set; }

    public string? Phone { get; set; }

    public string? PersonalEmail { get; set; }

    public string? Address { get; set; }

    public string? ManagerEmail { get; set; }

    /// <summary>The manager when the form was filled, only to show it; the API reads the email.</summary>
    public string? ManagerName { get; set; }

    /// <summary>The day a change of position, department or manager takes effect; only asked when editing.</summary>
    public string? EffectiveFrom { get; set; }

    /// <summary>The version the form was filled from; a rejection keeps it.</summary>
    public int? Version { get; set; }

    public static EmployeeForm From(EmployeeResponse employee) => new()
    {
        FirstName = employee.FirstName,
        LastName = employee.LastName,
        DocumentTypeId = employee.DocumentTypeId.ToString(),
        DocumentNumber = employee.DocumentNumber,
        WorkEmail = employee.WorkEmail,
        HireDate = employee.HireDate.ToString(DateFormat, CultureInfo.InvariantCulture),
        PositionId = employee.PositionId.ToString(),
        DepartmentId = employee.DepartmentId.ToString(),
        Phone = employee.Phone,
        PersonalEmail = employee.PersonalEmail,
        Address = employee.Address,
        Version = employee.Version,
        ManagerEmail = employee.ManagerEmail,
        ManagerName = employee.ManagerName,
        EffectiveFrom = employee.Today.ToString(DateFormat, CultureInfo.InvariantCulture),
    };

    // What cannot be read goes as missing, and the API names the field.
    public EmployeeRequest ToRequest() => new(
        FirstName,
        LastName,
        Id(DocumentTypeId),
        DocumentNumber,
        WorkEmail,
        Date(HireDate),
        Id(PositionId),
        Id(DepartmentId),
        Phone,
        PersonalEmail,
        Address,
        Version,
        ManagerEmail,
        // Missing means today to the API, so what cannot be read goes as a day it refuses.
        string.IsNullOrWhiteSpace(EffectiveFrom) ? null : Date(EffectiveFrom) ?? DateOnly.MinValue);

    private static DateOnly? Date(string? value) =>
        DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static Guid? Id(string? value) => Guid.TryParse(value, out var id) ? id : null;
}
