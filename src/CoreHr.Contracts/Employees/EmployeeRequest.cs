using System.Text.Json.Serialization;

namespace CoreHr.Contracts.Employees;

/// <summary>The data of an employee as sent. Everything is optional here so a missing field can be named.</summary>
public sealed record EmployeeRequest(
    string? FirstName,
    string? LastName,
    [property: JsonConverter(typeof(UnreadableAsMissingGuid))] Guid? DocumentTypeId,
    string? DocumentNumber,
    string? WorkEmail,
    [property: JsonConverter(typeof(UnreadableAsMissingDate))] DateOnly? HireDate,
    [property: JsonConverter(typeof(UnreadableAsMissingGuid))] Guid? PositionId,
    [property: JsonConverter(typeof(UnreadableAsMissingGuid))] Guid? DepartmentId,
    string? Phone = null,
    string? PersonalEmail = null,
    string? Address = null,
    int? Version = null,
    string? ManagerEmail = null,
    DateOnly? EffectiveFrom = null);
