namespace CoreHr.Contracts.Employees;

/// <summary>
/// Someone in the org chart: who they are, what they do and who they report to, and whether they have a photo, which is never sent here. A boss that is
/// <see langword="null"/> makes the person a root.
/// </summary>
public sealed record OrgChartNodeResponse(Guid Id, Guid? ManagerId, string FirstName, string LastName, string? PositionName, bool HasPhoto);
