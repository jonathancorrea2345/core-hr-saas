namespace CoreHr.Contracts.Employees;

/// <summary>One situation of an employee and the day it took effect, with the names of that moment.</summary>
public sealed record EmployeeHistoryEntry(DateOnly EffectiveFrom, string PositionName, string DepartmentPath, string? ManagerName);
