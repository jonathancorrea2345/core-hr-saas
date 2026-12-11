using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Contracts.Employees;
using CoreHr.Web.Authentication;

namespace CoreHr.Web.Employees;

/// <summary>
/// How an import ended: <see cref="Imported"/> goes with a success and <see cref="Rejection"/> with a refusal, which
/// is empty when the API did not say why.
/// </summary>
internal sealed record EmployeeImportOutcome(ApiStatus Status, int Imported = 0, EmployeeImportRejection? Rejection = null);

internal sealed record EmployeeImportTemplate(ApiStatus Status, byte[]? Data = null);

/// <summary>
/// The calls of the import. It has its own client because a file of a thousand employees takes longer than any other
/// call, and its refusals list the errors row by row.
/// </summary>
internal sealed class ApiEmployeeImportClient(HttpClient http, IHttpContextAccessor accessor)
{
    public async Task<EmployeeImportOutcome> ImportAsync(byte[] file, CancellationToken cancellationToken)
    {
        // The file is the body itself.
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/csv");

        return await http.SendInSessionAsync(
            accessor,
            HttpMethod.Post,
            "/employees/import",
            content,
            async response => response.StatusCode switch
            {
                HttpStatusCode.OK => await response.Content.ReadFromJsonAsync<EmployeeImportResponse>(cancellationToken) is { } done
                    ? new EmployeeImportOutcome(ApiStatus.Success, done.Imported)
                    : new EmployeeImportOutcome(ApiStatus.Unavailable),
                HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.RequestEntityTooLarge =>
                    new EmployeeImportOutcome(
                        ApiStatus.Rejected,
                        Rejection: await response.Content.ReadFromJsonAsync<EmployeeImportRejection>(cancellationToken)),
                _ => new EmployeeImportOutcome(ApiStatus.Unavailable),
            },
            status => new EmployeeImportOutcome(status),
            cancellationToken);
    }

    public Task<EmployeeImportTemplate> GetTemplateAsync(CancellationToken cancellationToken) =>
        http.SendInSessionAsync(
            accessor,
            HttpMethod.Get,
            "/employees/import/template",
            null,
            async response => response.IsSuccessStatusCode
                ? new EmployeeImportTemplate(ApiStatus.Success, await response.Content.ReadAsByteArrayAsync(cancellationToken))
                : new EmployeeImportTemplate(ApiStatus.Unavailable),
            status => new EmployeeImportTemplate(status),
            cancellationToken);
}
