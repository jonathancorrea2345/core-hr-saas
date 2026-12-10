using System.Security.Claims;
using System.Text;
using CoreHr.Api.Departments;
using CoreHr.Contracts.Employees;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.Employees;

/// <summary>The import of employees from a CSV, for HR. The company comes from the signed-in account, never from the file.</summary>
internal static class EmployeeImportEndpoints
{
    // With the byte order mark, so that a spreadsheet saves the accents as UTF-8; the reader accepts it.
    private static readonly byte[] Template =
        [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(string.Join(',', EmployeeCsvColumns.All) + "\r\n")];

    public static void MapEmployeeImport(this IEndpointRouteBuilder app)
    {
        var import = app.MapGroup("/employees/import").RequireAuthorization(DepartmentEndpoints.HrPolicy);

        import.MapPost("/", ImportAsync);
        import.MapGet("/template", () => Results.File(Template, "text/csv; charset=utf-8", "employees-template.csv"));
    }

    // The file is the body itself, and it is not kept.
    private static async Task<IResult> ImportAsync(
        HttpRequest request, ClaimsPrincipal user, EmployeeAdministration administration, CancellationToken cancellationToken)
    {
        if (request.ContentLength > EmployeeCsvReader.MaxBytes)
        {
            return Refuse(EmployeeCsvError.TooLarge);
        }

        var file = EmployeeCsvReader.Read(
            await OwnProfileEndpoints.ReadAtMostAsync(request.Body, EmployeeCsvReader.MaxBytes + 1, cancellationToken));
        if (file.Error is { } error)
        {
            return Refuse(error, file.Header, file.Row);
        }

        var accountId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await administration.ImportAsync(accountId, file.Rows, cancellationToken);
        if (result.Errors.Count > 0)
        {
            return Problem(
                EmployeeImportProblem.RowsTitle,
                new()
                {
                    ["errors"] = result.Errors
                        .Select(found => new EmployeeImportRowError(found.Row, found.Column, ReasonOf(found.Reason)))
                        .ToList(),
                });
        }

        // The rows passed but the database refused them: something changed at the same moment.
        return result.Status switch
        {
            EmployeeStatus.Done => Results.Ok(new EmployeeImportResponse(result.Imported)),
            EmployeeStatus.DuplicateDocument => Conflict(EmployeeProblem.DuplicateDocumentTitle),
            EmployeeStatus.DuplicateWorkEmail => Conflict(EmployeeProblem.DuplicateWorkEmailTitle),
            _ => Conflict(EmployeeImportProblem.ChangedTitle),
        };
    }

    private static IResult Refuse(EmployeeCsvError error, string? header = null, int? row = null)
    {
        var title = error switch
        {
            EmployeeCsvError.TooLarge => EmployeeImportProblem.TooLargeTitle,
            EmployeeCsvError.NotUtf8 => EmployeeImportProblem.NotUtf8Title,
            EmployeeCsvError.Malformed => EmployeeImportProblem.MalformedTitle,
            EmployeeCsvError.MissingHeader => EmployeeImportProblem.MissingHeaderTitle,
            EmployeeCsvError.UnknownHeader => EmployeeImportProblem.UnknownHeaderTitle,
            EmployeeCsvError.NoRows => EmployeeImportProblem.NoRowsTitle,
            _ => EmployeeImportProblem.TooManyRowsTitle,
        };
        var details = new Dictionary<string, object?>();
        if (header is not null)
        {
            details["header"] = header;
        }

        if (row is not null)
        {
            details["row"] = row;
        }

        return Problem(
            title,
            details,
            error == EmployeeCsvError.TooLarge ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status400BadRequest);
    }

    private static string ReasonOf(EmployeeImportReason reason) =>
        reason switch
        {
            EmployeeImportReason.Invalid => EmployeeImportReasons.Invalid,
            EmployeeImportReason.Unknown => EmployeeImportReasons.Unknown,
            EmployeeImportReason.Ambiguous => EmployeeImportReasons.Ambiguous,
            EmployeeImportReason.Duplicate => EmployeeImportReasons.Duplicate,
            EmployeeImportReason.DuplicateInFile => EmployeeImportReasons.DuplicateInFile,
            EmployeeImportReason.UnknownManager => EmployeeImportReasons.UnknownManager,
            _ => EmployeeImportReasons.ReportingCycle,
        };

    private static IResult Problem(
        string title, Dictionary<string, object?> details, int statusCode = StatusCodes.Status400BadRequest) =>
        Results.Problem(statusCode: statusCode, title: title, extensions: details);

    private static IResult Conflict(string title) => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: title);
}
