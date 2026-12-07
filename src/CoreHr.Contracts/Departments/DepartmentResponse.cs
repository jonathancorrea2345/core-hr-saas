namespace CoreHr.Contracts.Departments;

public sealed record DepartmentResponse(Guid Id, string Name, Guid? ParentId);
