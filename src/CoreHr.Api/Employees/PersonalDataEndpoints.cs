using System.Security.Claims;
using CoreHr.Api.Departments;
using CoreHr.Contracts.Employees;
using CoreHr.Domain.Employees;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.Employees;

/// <summary>
/// The download of the personal data of an employee: HR takes anyone of its company, and any account with an employee
/// record takes its own, whatever its role.
/// </summary>
internal static class PersonalDataEndpoints
{
    public static void MapPersonalData(this IEndpointRouteBuilder app)
    {
        app.MapGet("/employees/{id:guid}/data-export", ExportAsync).RequireAuthorization(DepartmentEndpoints.HrPolicy);

        // Outside the /me group, which only the Employee role reaches.
        app.MapGet("/me/data-export", ExportOwnAsync).RequireAuthorization(OrgChartEndpoints.CompanyAccountPolicy);
    }

    private static async Task<IResult> ExportAsync(
        Guid id, ClaimsPrincipal user, PersonalDataReader reader, CancellationToken cancellationToken) =>
        Answer(await reader.ReadAsync(id, AccountId(user), cancellationToken));

    private static async Task<IResult> ExportOwnAsync(
        ClaimsPrincipal user, PersonalDataReader reader, CancellationToken cancellationToken) =>
        Answer(await reader.ReadOwnAsync(AccountId(user), cancellationToken));

    private static IResult Answer(PersonalData? data) =>
        data is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: EmployeeProblem.NotFoundTitle)
            : Results.Ok(ToExport(data));

    private static PersonalDataExport ToExport(PersonalData data)
    {
        var employee = data.Employee;

        return new(
            employee.FirstName, employee.LastName, data.DocumentType, employee.DocumentNumber, employee.WorkEmail,
            employee.PersonalEmail, employee.Phone, employee.Address, employee.HireDate, employee.TerminatedOn,
            data.Position, data.Department, FullName(data.Manager),
            [.. data.History.Select(row => new ExportedAssignment(
                row.Entry.EffectiveFrom, row.Entry.PositionName, row.Entry.DepartmentPath, FullName(row.Manager)))],
            [.. data.Terminations.Select(termination => new ExportedTermination(
                termination.TerminatedOn, Termination.NameOf(termination.Reason), termination.RehiredOn))],
            data.Photo is null ? null : new ExportedPhoto(data.Photo.ContentType, data.Photo.Data),
            [.. data.Accounts.Select(account => new ExportedAccount(account.Email!, account.Role.ToString(), StatusOf(account)))]);
    }

    private static string? FullName(Employee? employee) =>
        employee is null ? null : $"{employee.FirstName} {employee.LastName}";

    private static string StatusOf(Account account) =>
        account.IsDeactivated ? "deactivated" : account.PasswordHash is null ? "pending" : "active";

    private static Guid AccountId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
