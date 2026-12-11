using System.Net;
using CoreHr.Web.Authentication;

namespace CoreHr.Web.Employees;

internal sealed record PersonalDataFile(ApiStatus Status, byte[]? Data = null);

/// <summary>The file with the personal data of an employee, passed on as the API gives it.</summary>
internal sealed class ApiPersonalDataClient(HttpClient http, IHttpContextAccessor accessor)
{
    public Task<PersonalDataFile> GetAsync(Guid employeeId, CancellationToken cancellationToken) =>
        ReadAsync($"/employees/{employeeId}/data-export", cancellationToken);

    public Task<PersonalDataFile> GetOwnAsync(CancellationToken cancellationToken) =>
        ReadAsync("/me/data-export", cancellationToken);

    private Task<PersonalDataFile> ReadAsync(string path, CancellationToken cancellationToken) =>
        http.SendInSessionAsync(
            accessor,
            HttpMethod.Get,
            path,
            null,
            async response => response.StatusCode switch
            {
                HttpStatusCode.OK => new PersonalDataFile(ApiStatus.Success, await response.Content.ReadAsByteArrayAsync(cancellationToken)),
                HttpStatusCode.NotFound => new PersonalDataFile(ApiStatus.NotFound),
                _ => new PersonalDataFile(ApiStatus.Unavailable),
            },
            status => new PersonalDataFile(status),
            cancellationToken);
}
