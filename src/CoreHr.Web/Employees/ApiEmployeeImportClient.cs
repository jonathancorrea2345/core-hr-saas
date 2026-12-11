using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Employees;
using CoreHr.Web.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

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

        return await SendAsync(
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
        SendAsync(
            HttpMethod.Get,
            "/employees/import/template",
            null,
            async response => response.IsSuccessStatusCode
                ? new EmployeeImportTemplate(ApiStatus.Success, await response.Content.ReadAsByteArrayAsync(cancellationToken))
                : new EmployeeImportTemplate(ApiStatus.Unavailable),
            status => new EmployeeImportTemplate(status),
            cancellationToken);

    // What every call has in common: the token of the session, the refusals of access and an API that does not answer.
    private async Task<T> SendAsync<T>(
        HttpMethod method,
        string path,
        HttpContent? content,
        Func<HttpResponseMessage, Task<T>> read,
        Func<ApiStatus, T> failed,
        CancellationToken cancellationToken)
    {
        var token = accessor.HttpContext is { } context
            ? await context.GetTokenAsync(CookieAuthenticationDefaults.AuthenticationScheme, SignInEndpoints.AccessTokenName)
            : null;
        if (string.IsNullOrEmpty(token))
        {
            return failed(ApiStatus.SessionRejected);
        }

        try
        {
            using var request = new HttpRequestMessage(method, path) { Content = content };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(request, cancellationToken);

            return response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => failed(ApiStatus.SessionRejected),
                HttpStatusCode.Forbidden => failed(
                    await IsPasswordChangeAsync(response, cancellationToken) ? ApiStatus.PasswordChangePending : ApiStatus.Forbidden),
                _ => await read(response),
            };
        }
        catch (HttpRequestException)
        {
            return failed(ApiStatus.Unavailable);
        }
        catch (JsonException)
        {
            return failed(ApiStatus.Unavailable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The request timed out.
            return failed(ApiStatus.Unavailable);
        }
    }

    private static async Task<bool> IsPasswordChangeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<Problem>(cancellationToken))?.Title == PasswordChangeProblem.Title;
        }
        catch (JsonException)
        {
            // A refusal with no problem details, such as the plain 403 of a role.
            return false;
        }
    }

    private sealed record Problem(string? Title);
}
