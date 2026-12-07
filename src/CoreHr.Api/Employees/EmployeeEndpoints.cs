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

        employees.MapPost("/", CreateAsync);
        employees.MapGet("/{id:guid}", GetAsync);
        employees.MapPut("/{id:guid}", EditAsync);
    }

    private static async Task<IResult> GetAsync(Guid id, EmployeeAdministration administration, CancellationToken cancellationToken) =>
        await administration.FindAsync(id, cancellationToken) is { } employee
            ? Results.Ok(ToResponse(employee))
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

        var result = await administration.CreateAsync(AccountId(user), details, cancellationToken);

        return result.Status == EmployeeStatus.Done
            ? Results.Created($"/employees/{result.Employee!.Id}", ToResponse(result.Employee))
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
        if (Employee.InvalidFields(details) is { Count: > 0 } invalid)
        {
            return Invalid(invalid, "The value is missing or not valid.");
        }

        return Answer(await administration.EditAsync(AccountId(user), id, details, cancellationToken));
    }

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

    private static EmployeeResponse ToResponse(Employee employee) =>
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
            employee.Address);

    private static IResult Invalid(IReadOnlyList<string> fields, string message) =>
        Results.ValidationProblem(
            fields.ToDictionary(field => field, _ => new[] { message }), title: EmployeeProblem.InvalidTitle);

    private static IResult Answer(EmployeeResult result) =>
        result.Status switch
        {
            EmployeeStatus.Done => Results.NoContent(),
            // The same answer for something of another company and for something that does not exist.
            EmployeeStatus.UnknownReference => Invalid(result.UnknownFields!, "It does not exist."),
            EmployeeStatus.DuplicateDocument => Conflict(EmployeeProblem.DuplicateDocumentTitle),
            EmployeeStatus.DuplicateWorkEmail => Conflict(EmployeeProblem.DuplicateWorkEmailTitle),
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: EmployeeProblem.NotFoundTitle),
        };

    private static IResult Conflict(string title) => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: title);
}
