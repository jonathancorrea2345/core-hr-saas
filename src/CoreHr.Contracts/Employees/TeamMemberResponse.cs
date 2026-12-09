namespace CoreHr.Contracts.Employees;

/// <summary>What a manager sees of someone in their team: working data only, never anything personal.</summary>
public sealed record TeamMemberResponse(
    Guid Id,
    string FirstName,
    string LastName,
    string WorkEmail,
    string? PositionName,
    string? DepartmentName,
    string? ManagerName,
    DateOnly HireDate);

/// <summary>One page of a team.</summary>
/// <param name="Total">How many people the team has, in all the pages.</param>
public sealed record TeamListResponse(IReadOnlyList<TeamMemberResponse> Items, int Total, int Page, int PageSize);
