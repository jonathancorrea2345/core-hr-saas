using CoreHr.Contracts.Departments;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Organization;

namespace CoreHr.Api.Departments;

/// <summary>The departments of a company, kept by HR. The company comes from the signed-in account, never from the request.</summary>
public static class DepartmentEndpoints
{
    public const string HrPolicy = "Hr";

    public static void MapDepartments(this IEndpointRouteBuilder app)
    {
        var departments = app.MapGroup("/departments").RequireAuthorization(HrPolicy);

        departments.MapGet("/", ListAsync);
        departments.MapPost("/", CreateAsync);
        departments.MapPut("/{id:guid}", UpdateAsync);
        departments.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(DepartmentAdministration administration, CancellationToken cancellationToken) =>
        Results.Ok((await administration.ListAsync(cancellationToken)).Select(ToResponse));

    private static async Task<IResult> CreateAsync(
        DepartmentRequest request, DepartmentAdministration administration, CancellationToken cancellationToken)
    {
        if (request is null || !Department.IsValidName(request.Name))
        {
            return InvalidName();
        }

        var result = await administration.CreateAsync(request.Name, request.ParentId, cancellationToken);

        // No Location header: there is no GET by id to point to.
        return result.Status == DepartmentStatus.Done
            ? Results.Json(ToResponse(result.Department!), statusCode: StatusCodes.Status201Created)
            : Answer(result.Status);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id, DepartmentRequest request, DepartmentAdministration administration, CancellationToken cancellationToken)
    {
        if (request is null || !Department.IsValidName(request.Name))
        {
            return InvalidName();
        }

        return Answer(await administration.UpdateAsync(id, request.Name, request.ParentId, cancellationToken));
    }

    private static async Task<IResult> DeleteAsync(Guid id, DepartmentAdministration administration, CancellationToken cancellationToken) =>
        Answer(await administration.DeleteAsync(id, cancellationToken));

    private static DepartmentResponse ToResponse(Department department) => new(department.Id, department.Name, department.ParentId);

    private static IResult InvalidName() =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: DepartmentProblem.InvalidNameTitle);

    private static IResult Answer(DepartmentStatus status) =>
        status switch
        {
            DepartmentStatus.Done => Results.NoContent(),
            DepartmentStatus.ParentNotFound => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest, title: DepartmentProblem.ParentNotFoundTitle),
            DepartmentStatus.InUse => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: DepartmentProblem.InUseTitle),
            DepartmentStatus.DuplicateName => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: DepartmentProblem.DuplicateNameTitle),
            DepartmentStatus.Cycle => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: DepartmentProblem.CycleTitle),
            DepartmentStatus.HasChildren => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: DepartmentProblem.HasChildrenTitle),
            // The same answer for a department of another company and for one that does not exist.
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: DepartmentProblem.NotFoundTitle),
        };
}
