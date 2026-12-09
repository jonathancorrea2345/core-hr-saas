using System.Text.Json.Serialization;

namespace CoreHr.Contracts.Employees;

/// <summary>
/// Bringing back an employee who left, as sent. Everything is optional here so a missing field can be named.
/// A <paramref name="RehiredOn"/> equal to the day of the termination annuls it.
/// <paramref name="ManagerEmail"/> is the work email of the new manager; blank for none.
/// </summary>
public sealed record RehireRequest(
    [property: JsonConverter(typeof(UnreadableAsMissingDate))] DateOnly? RehiredOn,
    Guid? PositionId,
    Guid? DepartmentId,
    string? ManagerEmail = null,
    int? Version = null);
