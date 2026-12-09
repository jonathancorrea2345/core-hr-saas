using System.Security.Claims;
using CoreHr.Contracts.Employees;
using CoreHr.Domain.Employees;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.Employees;

/// <summary>The record of the signed-in employee. The person comes from the account, never from the request.</summary>
internal static class OwnProfileEndpoints
{
    public const string EmployeePolicy = "Employee";

    public static void MapOwnProfile(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/me").RequireAuthorization(EmployeePolicy);

        me.MapGet("/", ReadAsync);
        me.MapPut("/", ChangeContactAsync);
    }

    private static async Task<IResult> ReadAsync(ClaimsPrincipal user, OwnProfile profile, CancellationToken cancellationToken)
    {
        var result = await profile.ReadAsync(AccountId(user), cancellationToken);

        return result.Status == EmployeeStatus.Done ? Results.Ok(ToResponse(result)) : NotFound();
    }

    private static async Task<IResult> ChangeContactAsync(
        ContactRequest request, ClaimsPrincipal user, OwnProfile profile, CancellationToken cancellationToken)
    {
        var invalid = Employee.InvalidContactFields(request.Phone, request.PersonalEmail, request.Address).ToList();
        if (request.Version is null)
        {
            invalid.Add("version");
        }

        if (invalid.Count > 0)
        {
            return Results.ValidationProblem(
                invalid.ToDictionary(field => field, _ => new[] { "The value is missing or not valid." }), title: EmployeeProblem.InvalidTitle);
        }

        var result = await profile.ChangeContactAsync(
            AccountId(user), request.Version!.Value, request.Phone, request.PersonalEmail, request.Address, cancellationToken);

        return result.Status switch
        {
            EmployeeStatus.Done => Results.NoContent(),
            EmployeeStatus.Stale => Conflict(EmployeeProblem.StaleTitle),
            EmployeeStatus.Terminated => Conflict(EmployeeProblem.TerminatedTitle),
            _ => NotFound(),
        };
    }

    private static EmployeeResponse ToResponse(EmployeeResult result)
    {
        var employee = result.Employee!;
        var manager = result.Manager;

        return new(
            employee.Id, employee.FirstName, employee.LastName, employee.DocumentTypeId, employee.DocumentNumber, employee.WorkEmail,
            employee.HireDate, employee.PositionId, employee.DepartmentId, employee.Phone, employee.PersonalEmail, employee.Address,
            employee.Version, manager?.WorkEmail, manager is null ? null : $"{manager.FirstName} {manager.LastName}", result.Today,
            employee.TerminatedOn);
    }

    private static IResult NotFound() => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: EmployeeProblem.NotFoundTitle);

    private static IResult Conflict(string title) => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: title);

    private static Guid AccountId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
