using CoreHr.Api.Departments;
using CoreHr.Contracts.Positions;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Organization;

namespace CoreHr.Api.Positions;

/// <summary>The positions of a company, kept by HR. The company comes from the signed-in account, never from the request.</summary>
public static class PositionEndpoints
{
    public static void MapPositions(this IEndpointRouteBuilder app)
    {
        var positions = app.MapGroup("/positions").RequireAuthorization(DepartmentEndpoints.HrPolicy);

        positions.MapGet("/", ListAsync);
        positions.MapPost("/", CreateAsync);
        positions.MapPut("/{id:guid}", RenameAsync);
        positions.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(PositionAdministration administration, CancellationToken cancellationToken) =>
        Results.Ok((await administration.ListAsync(cancellationToken)).Select(ToResponse));

    private static async Task<IResult> CreateAsync(
        PositionRequest request, PositionAdministration administration, CancellationToken cancellationToken)
    {
        if (request is null || !Position.IsValidName(request.Name))
        {
            return InvalidName();
        }

        var result = await administration.CreateAsync(request.Name, cancellationToken);

        // No Location header: there is no GET by id to point to.
        return result.Status == PositionStatus.Done
            ? Results.Json(ToResponse(result.Position!), statusCode: StatusCodes.Status201Created)
            : Answer(result.Status);
    }

    private static async Task<IResult> RenameAsync(
        Guid id, PositionRequest request, PositionAdministration administration, CancellationToken cancellationToken)
    {
        if (request is null || !Position.IsValidName(request.Name))
        {
            return InvalidName();
        }

        return Answer(await administration.RenameAsync(id, request.Name, cancellationToken));
    }

    private static async Task<IResult> DeleteAsync(Guid id, PositionAdministration administration, CancellationToken cancellationToken) =>
        Answer(await administration.DeleteAsync(id, cancellationToken));

    private static PositionResponse ToResponse(Position position) => new(position.Id, position.Name);

    private static IResult InvalidName() =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: PositionProblem.InvalidNameTitle);

    private static IResult Answer(PositionStatus status) =>
        status switch
        {
            PositionStatus.Done => Results.NoContent(),
            PositionStatus.InUse => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: PositionProblem.InUseTitle),
            PositionStatus.DuplicateName => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: PositionProblem.DuplicateNameTitle),
            // The same answer for a position of another company and for one that does not exist.
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: PositionProblem.NotFoundTitle),
        };
}
