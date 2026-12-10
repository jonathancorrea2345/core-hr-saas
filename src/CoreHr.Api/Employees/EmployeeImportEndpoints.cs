using System.Text;
using CoreHr.Api.Departments;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.Employees;

/// <summary>The import of employees from a CSV, for HR.</summary>
internal static class EmployeeImportEndpoints
{
    // With the byte order mark, so that a spreadsheet saves the accents as UTF-8; the reader accepts it.
    private static readonly byte[] Template =
        [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(string.Join(',', EmployeeCsvColumns.All) + "\r\n")];

    public static void MapEmployeeImport(this IEndpointRouteBuilder app)
    {
        var import = app.MapGroup("/employees/import").RequireAuthorization(DepartmentEndpoints.HrPolicy);

        import.MapGet("/template", () => Results.File(Template, "text/csv; charset=utf-8", "employees-template.csv"));
    }
}
