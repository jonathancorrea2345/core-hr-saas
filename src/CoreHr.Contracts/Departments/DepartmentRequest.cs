namespace CoreHr.Contracts.Departments;

/// <summary>The name of a department and the department it sits under, or null for a root.</summary>
public sealed record DepartmentRequest(string Name, Guid? ParentId);
