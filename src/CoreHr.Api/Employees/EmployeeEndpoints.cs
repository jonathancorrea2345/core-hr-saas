using System.Security.Claims;
using CoreHr.Api.Departments;
using CoreHr.Contracts.Employees;
using CoreHr.Domain.Employees;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.Employees;

/// <summary>The employees of a company, kept by HR. The company comes from the signed-in account, never from the request.</summary>
internal static class EmployeeEndpoints
{
    public static void MapEmployees(this IEndpointRouteBuilder app)
    {
        var employees = app.MapGroup("/employees").RequireAuthorization(DepartmentEndpoints.HrPolicy);

        employees.MapGet("/", SearchAsync);
        employees.MapPost("/", CreateAsync);
        employees.MapGet("/{id:guid}", GetAsync);
        employees.MapPut("/{id:guid}", EditAsync);
        employees.MapGet("/{id:guid}/history", HistoryAsync);
        employees.MapPost("/{id:guid}/termination", TerminateAsync);
        employees.MapPost("/{id:guid}/rehire", RehireAsync);
        employees.MapPost("/{id:guid}/anonymization", AnonymizeAsync);
    }

    private static async Task<IResult> SearchAsync(
        string? name,
        Guid? departmentId,
        Guid? positionId,
        string? status,
        int? page,
        EmployeeAdministration administration,
        CancellationToken cancellationToken)
    {
        // Capped so the number of rows to skip still fits.
        var number = Math.Clamp(page ?? 1, 1, int.MaxValue / EmployeeAdministration.PageSize);

        // Active unless asked otherwise; a status nobody has lists nobody, as a name no one can hold does.
        if (!Employee.TryReadNameSearch(name, out var term) || status is not (null or "active" or "terminated"))
        {
            return Results.Ok(new EmployeeListResponse([], 0, number, EmployeeAdministration.PageSize));
        }

        var found = await administration.SearchAsync(
            new EmployeeSearch(term, departmentId, positionId, number, status == "terminated"), cancellationToken);

        return Results.Ok(new EmployeeListResponse(
            [.. found.Rows.Select(row => new EmployeeSummary(
                row.Id, row.FirstName, row.LastName, row.WorkEmail, row.PositionName, row.DepartmentName, row.DepartmentId, row.TerminatedOn))],
            found.Total,
            number,
            EmployeeAdministration.PageSize));
    }

    private static async Task<IResult> GetAsync(Guid id, EmployeeAdministration administration, CancellationToken cancellationToken)
    {
        var result = await administration.FindAsync(id, cancellationToken);

        return result.Status == EmployeeStatus.Done ? Results.Ok(ToResponse(result.Employee!, result.Manager, result.Today)) : Answer(result);
    }

    private static async Task<IResult> HistoryAsync(Guid id, EmployeeAdministration administration, CancellationToken cancellationToken) =>
        await administration.HistoryAsync(id, cancellationToken) is { } rows
            ? Results.Ok(rows.Select(row => new EmployeeHistoryEntry(
                row.EffectiveFrom, row.PositionName, row.DepartmentPath, row.ManagerName,
                row.TerminationReason is null ? EmployeeHistoryEntry.AssignmentKind : EmployeeHistoryEntry.TerminationKind,
                row.TerminationReason)))
            : Answer(new EmployeeResult(EmployeeStatus.NotFound));

    private static async Task<IResult> CreateAsync(
        EmployeeRequest request,
        ClaimsPrincipal user,
        EmployeeAdministration administration,
        CancellationToken cancellationToken)
    {
        var details = ToDetails(request);
        if (Employee.InvalidFields(details) is { Count: > 0 } invalid)
        {
            return Invalid(invalid, "The value is missing or not valid.");
        }

        var result = await administration.CreateAsync(AccountId(user), details, request.ManagerEmail, cancellationToken);

        return result.Status == EmployeeStatus.Done
            ? Results.Created($"/employees/{result.Employee!.Id}", ToResponse(result.Employee, result.Manager, result.Today))
            : Answer(result);
    }

    private static async Task<IResult> EditAsync(
        Guid id,
        EmployeeRequest request,
        ClaimsPrincipal user,
        EmployeeAdministration administration,
        CancellationToken cancellationToken)
    {
        var details = ToDetails(request);
        var invalid = Employee.InvalidFields(details);
        if (request.Version is not { } version)
        {
            return Invalid([.. invalid, "version"], "The value is missing or not valid.");
        }

        if (invalid.Count > 0)
        {
            return Invalid(invalid, "The value is missing or not valid.");
        }

        return Answer(await administration.EditAsync(
            AccountId(user), id, version, details, request.ManagerEmail, request.EffectiveFrom, cancellationToken));
    }

    private static async Task<IResult> TerminateAsync(
        Guid id,
        TerminationRequest request,
        ClaimsPrincipal user,
        EmployeeAdministration administration,
        CancellationToken cancellationToken)
    {
        var invalid = new List<string>();
        if (request.TerminatedOn is null)
        {
            invalid.Add(EmployeeFields.TerminatedOn);
        }

        if (!Termination.TryReadReason(request.Reason, out var reason))
        {
            invalid.Add(EmployeeFields.Reason);
        }

        if (request.Version is null)
        {
            invalid.Add("version");
        }

        if (invalid.Count > 0)
        {
            return Invalid(invalid, "The value is missing or not valid.");
        }

        return Answer(await administration.TerminateAsync(
            AccountId(user), id, request.Version!.Value, request.TerminatedOn!.Value, reason, request.NewManagerEmail, cancellationToken));
    }

    private static async Task<IResult> RehireAsync(
        Guid id,
        RehireRequest request,
        ClaimsPrincipal user,
        EmployeeAdministration administration,
        CancellationToken cancellationToken)
    {
        var invalid = new List<string>();
        if (request.RehiredOn is null)
        {
            invalid.Add(EmployeeFields.RehiredOn);
        }

        if (request.PositionId is null || request.PositionId == Guid.Empty)
        {
            invalid.Add(EmployeeFields.Position);
        }

        if (request.DepartmentId is null || request.DepartmentId == Guid.Empty)
        {
            invalid.Add(EmployeeFields.Department);
        }

        if (request.Version is null)
        {
            invalid.Add("version");
        }

        if (invalid.Count > 0)
        {
            return Invalid(invalid, "The value is missing or not valid.");
        }

        return Answer(await administration.RehireAsync(
            AccountId(user), id, request.Version!.Value, request.RehiredOn!.Value,
            request.PositionId!.Value, request.DepartmentId!.Value, request.ManagerEmail, cancellationToken));
    }

    private static async Task<IResult> AnonymizeAsync(
        Guid id,
        AnonymizationRequest request,
        ClaimsPrincipal user,
        EmployeeAdministration administration,
        CancellationToken cancellationToken) =>
        request.Version is { } version
            ? Answer(await administration.AnonymizeAsync(AccountId(user), id, version, cancellationToken))
            : Invalid(["version"], "The value is missing or not valid.");

    private static Guid AccountId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // A missing id becomes the empty one, which the domain reports as invalid.
    private static EmployeeDetails ToDetails(EmployeeRequest request) =>
        new(
            request.FirstName,
            request.LastName,
            request.DocumentTypeId ?? Guid.Empty,
            request.DocumentNumber,
            request.WorkEmail,
            request.HireDate,
            request.PositionId ?? Guid.Empty,
            request.DepartmentId ?? Guid.Empty,
            request.Phone,
            request.PersonalEmail,
            request.Address);

    private static EmployeeResponse ToResponse(Employee employee, Employee? manager, DateOnly today) =>
        new(
            employee.Id,
            employee.FirstName,
            employee.LastName,
            employee.DocumentTypeId,
            employee.DocumentNumber,
            employee.WorkEmail,
            employee.HireDate,
            employee.PositionId,
            employee.DepartmentId,
            employee.Phone,
            employee.PersonalEmail,
            employee.Address,
            employee.Version,
            manager?.WorkEmail,
            manager is null ? null : $"{manager.FirstName} {manager.LastName}",
            today,
            employee.TerminatedOn,
            IsAnonymized: employee.IsAnonymized);

    private static IResult Invalid(IReadOnlyList<string> fields, string message) =>
        Results.ValidationProblem(
            fields.ToDictionary(field => field, _ => new[] { message }), title: EmployeeProblem.InvalidTitle);

    private static IResult Answer(EmployeeResult result) =>
        result.Status switch
        {
            EmployeeStatus.Done => Results.NoContent(),
            // The same answer for something of another company and for something that does not exist.
            EmployeeStatus.UnknownReference => Invalid(result.Fields!, "It does not exist."),
            EmployeeStatus.DateNotAllowed => Invalid(result.Fields!, "The history does not allow this date."),
            EmployeeStatus.DuplicateDocument => Conflict(EmployeeProblem.DuplicateDocumentTitle),
            EmployeeStatus.DuplicateWorkEmail => Conflict(EmployeeProblem.DuplicateWorkEmailTitle),
            EmployeeStatus.Stale => Conflict(EmployeeProblem.StaleTitle),
            EmployeeStatus.ReportingCycle => Conflict(EmployeeProblem.ReportingCycleTitle),
            EmployeeStatus.Terminated => Conflict(EmployeeProblem.TerminatedTitle),
            EmployeeStatus.NotTerminated => Conflict(EmployeeProblem.NotTerminatedTitle),
            EmployeeStatus.Anonymized => Conflict(EmployeeProblem.AnonymizedTitle),
            EmployeeStatus.PrivilegedAccount => Conflict(EmployeeProblem.PrivilegedAccountTitle),
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: EmployeeProblem.NotFoundTitle),
        };

    private static IResult Conflict(string title) => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: title);
}
