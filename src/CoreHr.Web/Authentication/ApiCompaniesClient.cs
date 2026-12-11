using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Companies;
using CoreHr.Contracts.DocumentTypes;
using CoreHr.Contracts.Departments;
using CoreHr.Contracts.Employees;
using CoreHr.Contracts.News;
using CoreHr.Contracts.Positions;
using CoreHr.Contracts.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CoreHr.Web.Authentication;

internal enum ApiStatus
{
    Success,

    /// <summary>The API did not accept the data; <see cref="ApiResult.Problem"/> says why.</summary>
    Rejected,

    /// <summary>The API no longer accepts the session, as when the company was suspended.</summary>
    SessionRejected,

    /// <summary>The account still has to replace its initial password.</summary>
    PasswordChangePending,

    /// <summary>The account has no permission for this, whatever its password.</summary>
    Forbidden,

    /// <summary>The API did its work but the mail did not leave, as when an invitation is created and cannot be sent.</summary>
    MailFailed,

    /// <summary>The API says the thing asked for does not exist.</summary>
    NotFound,

    Unavailable,
}

internal record ApiResult(ApiStatus Status, string? Problem = null)
{
    /// <summary>The fields a rejection names, when it names them.</summary>
    public IReadOnlyList<string>? InvalidFields { get; init; }
}

internal sealed record ApiResult<T>(ApiStatus Status, T? Value = default, string? Problem = null) : ApiResult(Status, Problem);

/// <summary>A photo as the API gave it; with <paramref name="NotModified"/> there is no picture because the caller already has it.</summary>
internal sealed record PhotoResult(
    ApiStatus Status, string? ContentType = null, byte[]? Data = null, string? ETag = null, bool NotModified = false);

/// <summary>
/// Calls the API with the token of the current session, which only lives inside the encrypted cookie.
/// Every call ends in a status, never in an exception the page would have to know about.
/// </summary>
internal sealed class ApiCompaniesClient(HttpClient http, IHttpContextAccessor accessor)
{
    public Task<ApiResult<AccessTokenResponse>> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken) =>
        SendAsync<AccessTokenResponse>(
            HttpMethod.Post, "/auth/change-password", new ChangePasswordRequest(currentPassword, newPassword), cancellationToken);

    public Task<ApiResult<IReadOnlyList<CompanyResponse>>> ListCompaniesAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<CompanyResponse>>(HttpMethod.Get, "/companies", null, cancellationToken);

    public Task<ApiResult<CompanyResponse>> RegisterCompanyAsync(RegisterCompanyRequest request, CancellationToken cancellationToken) =>
        SendAsync<CompanyResponse>(HttpMethod.Post, "/companies", request, cancellationToken);

    public Task<ApiResult<CompanyConfigurationResponse>> GetConfigurationAsync(CancellationToken cancellationToken) =>
        SendAsync<CompanyConfigurationResponse>(HttpMethod.Get, "/company", null, cancellationToken);

    public Task<ApiResult<CompanyConfigurationResponse>> UpdateConfigurationAsync(
        UpdateCompanyConfigurationRequest request, CancellationToken cancellationToken) =>
        SendAsync<CompanyConfigurationResponse>(HttpMethod.Put, "/company", request, cancellationToken);

    public async Task<ApiResult> SuspendCompanyAsync(Guid companyId, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Post, $"/companies/{companyId}/suspend", null, cancellationToken);

    public async Task<ApiResult> ReactivateCompanyAsync(Guid companyId, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Post, $"/companies/{companyId}/reactivate", null, cancellationToken);

    public Task<ApiResult<IReadOnlyList<UserResponse>>> ListUsersAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<UserResponse>>(HttpMethod.Get, "/users", null, cancellationToken);

    public Task<ApiResult<UserResponse>> InviteUserAsync(string email, string role, CancellationToken cancellationToken) =>
        SendAsync<UserResponse>(HttpMethod.Post, "/users/invitations", new InviteUserRequest(email, role), cancellationToken);

    public async Task<ApiResult> ResendInvitationAsync(Guid userId, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Post, $"/users/{userId}/invitation", null, cancellationToken);

    public async Task<ApiResult> ChangeUserRoleAsync(Guid userId, string role, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Put, $"/users/{userId}/role", new ChangeUserRoleRequest(role), cancellationToken);

    public async Task<ApiResult> DeactivateUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Post, $"/users/{userId}/deactivation", null, cancellationToken);

    public Task<ApiResult<IReadOnlyList<DepartmentResponse>>> ListDepartmentsAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<DepartmentResponse>>(HttpMethod.Get, "/departments", null, cancellationToken);

    public async Task<ApiResult> CreateDepartmentAsync(string name, Guid? parentId, CancellationToken cancellationToken) =>
        await SendAsync<DepartmentResponse>(HttpMethod.Post, "/departments", new DepartmentRequest(name, parentId), cancellationToken);

    public async Task<ApiResult> UpdateDepartmentAsync(Guid id, string name, Guid? parentId, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Put, $"/departments/{id}", new DepartmentRequest(name, parentId), cancellationToken);

    public async Task<ApiResult> DeleteDepartmentAsync(Guid id, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Delete, $"/departments/{id}", null, cancellationToken);

    /// <param name="query">The filters and the page, already escaped, starting with a question mark.</param>
    public Task<ApiResult<EmployeeListResponse>> SearchEmployeesAsync(string query, CancellationToken cancellationToken) =>
        SendAsync<EmployeeListResponse>(HttpMethod.Get, "/employees" + query, null, cancellationToken);

    public Task<ApiResult<IReadOnlyList<OrgChartNodeResponse>>> GetOrgChartAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<OrgChartNodeResponse>>(HttpMethod.Get, "/org-chart", null, cancellationToken);

    public Task<ApiResult<EmployeeResponse>> GetOwnProfileAsync(CancellationToken cancellationToken) =>
        SendAsync<EmployeeResponse>(HttpMethod.Get, "/me", null, cancellationToken);

    public async Task<ApiResult> UpdateOwnContactAsync(ContactRequest request, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Put, "/me", request, cancellationToken);

    public async Task<ApiResult> PutOwnPhotoAsync(byte[] photo, CancellationToken cancellationToken)
    {
        // The API tells the type from the content, so what is declared here is only a placeholder.
        var content = new ByteArrayContent(photo);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        return await SendAsync<object>(HttpMethod.Put, "/me/photo", content, cancellationToken);
    }

    public async Task<ApiResult> RemoveOwnPhotoAsync(CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Delete, "/me/photo", null, cancellationToken);

    /// <summary>The photo of a colleague, or only that it did not change since <paramref name="knownETag"/>.</summary>
    public Task<PhotoResult> GetPhotoAsync(Guid id, string? knownETag, CancellationToken cancellationToken) =>
        GetImageAsync($"/employees/{id}/photo", knownETag, cancellationToken);

    /// <summary>The image of a piece of news, or only that it did not change since <paramref name="knownETag"/>.</summary>
    public Task<PhotoResult> GetNewsImageAsync(Guid id, string? knownETag, CancellationToken cancellationToken) =>
        GetImageAsync($"/news/{id}/image", knownETag, cancellationToken);

    public Task<ApiResult<NewsListResponse>> GetNewsAsync(int page, CancellationToken cancellationToken) =>
        SendAsync<NewsListResponse>(HttpMethod.Get, $"/news?page={page}", null, cancellationToken);

    public Task<ApiResult<NewsResponse>> GetNewsItemAsync(Guid id, CancellationToken cancellationToken) =>
        SendAsync<NewsResponse>(HttpMethod.Get, $"/news/{id}", null, cancellationToken);

    public Task<ApiResult<NewsResponse>> CreateNewsAsync(NewsRequest request, CancellationToken cancellationToken) =>
        SendAsync<NewsResponse>(HttpMethod.Post, "/news", request, cancellationToken);

    public async Task<ApiResult> UpdateNewsAsync(Guid id, NewsRequest request, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Put, $"/news/{id}", request, cancellationToken);

    public async Task<ApiResult> DeleteNewsAsync(Guid id, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Delete, $"/news/{id}", null, cancellationToken);

    public async Task<ApiResult> PutNewsImageAsync(Guid id, byte[] image, CancellationToken cancellationToken)
    {
        // The API tells the type from the content, so what is declared here is only a placeholder.
        var content = new ByteArrayContent(image);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        return await SendAsync<object>(HttpMethod.Put, $"/news/{id}/image", content, cancellationToken);
    }

    public async Task<ApiResult> RemoveNewsImageAsync(Guid id, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Delete, $"/news/{id}/image", null, cancellationToken);

    private async Task<PhotoResult> GetImageAsync(string path, string? knownETag, CancellationToken cancellationToken)
    {
        if (await TokenAsync() is not { Length: > 0 } token)
        {
            return new PhotoResult(ApiStatus.SessionRejected);
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (knownETag is not null)
            {
                request.Headers.TryAddWithoutValidation("If-None-Match", knownETag);
            }

            using var response = await http.SendAsync(request, cancellationToken);

            return response.StatusCode switch
            {
                HttpStatusCode.NotModified => new PhotoResult(ApiStatus.Success, NotModified: true, ETag: knownETag),
                HttpStatusCode.NotFound => new PhotoResult(ApiStatus.NotFound),
                HttpStatusCode.Unauthorized => new PhotoResult(ApiStatus.SessionRejected),
                HttpStatusCode.Forbidden => new PhotoResult(ApiStatus.Forbidden),
                _ when response.IsSuccessStatusCode => new PhotoResult(
                    ApiStatus.Success,
                    ContentType: response.Content.Headers.ContentType?.MediaType,
                    Data: await response.Content.ReadAsByteArrayAsync(cancellationToken),
                    ETag: response.Headers.ETag?.ToString()),
                _ => new PhotoResult(ApiStatus.Unavailable),
            };
        }
        catch (HttpRequestException)
        {
            return new PhotoResult(ApiStatus.Unavailable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new PhotoResult(ApiStatus.Unavailable);
        }
    }

    public Task<ApiResult<TeamListResponse>> GetTeamAsync(int page, CancellationToken cancellationToken) =>
        SendAsync<TeamListResponse>(HttpMethod.Get, $"/team?page={page}", null, cancellationToken);

    public Task<ApiResult<EmployeeResponse>> GetEmployeeAsync(Guid id, CancellationToken cancellationToken) =>
        SendAsync<EmployeeResponse>(HttpMethod.Get, $"/employees/{id}", null, cancellationToken);

    public Task<ApiResult<IReadOnlyList<EmployeeHistoryEntry>>> GetEmployeeHistoryAsync(Guid id, CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<EmployeeHistoryEntry>>(HttpMethod.Get, $"/employees/{id}/history", null, cancellationToken);

    public async Task<ApiResult> CreateEmployeeAsync(EmployeeRequest request, CancellationToken cancellationToken) =>
        await SendAsync<EmployeeResponse>(HttpMethod.Post, "/employees", request, cancellationToken);

    public async Task<ApiResult> UpdateEmployeeAsync(Guid id, EmployeeRequest request, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Put, $"/employees/{id}", request, cancellationToken);

    public async Task<ApiResult> TerminateEmployeeAsync(Guid id, TerminationRequest request, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Post, $"/employees/{id}/termination", request, cancellationToken);

    public async Task<ApiResult> AnonymizeEmployeeAsync(Guid id, AnonymizationRequest request, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Post, $"/employees/{id}/anonymization", request, cancellationToken);

    public async Task<ApiResult> RehireEmployeeAsync(Guid id, RehireRequest request, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Post, $"/employees/{id}/rehire", request, cancellationToken);

    public Task<ApiResult<IReadOnlyList<PositionResponse>>> ListPositionsAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<PositionResponse>>(HttpMethod.Get, "/positions", null, cancellationToken);

    public async Task<ApiResult> CreatePositionAsync(string name, CancellationToken cancellationToken) =>
        await SendAsync<PositionResponse>(HttpMethod.Post, "/positions", new PositionRequest(name), cancellationToken);

    public async Task<ApiResult> RenamePositionAsync(Guid id, string name, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Put, $"/positions/{id}", new PositionRequest(name), cancellationToken);

    public async Task<ApiResult> DeletePositionAsync(Guid id, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Delete, $"/positions/{id}", null, cancellationToken);

    public Task<ApiResult<IReadOnlyList<DocumentTypeResponse>>> ListDocumentTypesAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<DocumentTypeResponse>>(HttpMethod.Get, "/identity-document-types", null, cancellationToken);

    public async Task<ApiResult> CreateDocumentTypeAsync(string name, CancellationToken cancellationToken) =>
        await SendAsync<DocumentTypeResponse>(HttpMethod.Post, "/identity-document-types", new DocumentTypeRequest(name), cancellationToken);

    public async Task<ApiResult> RenameDocumentTypeAsync(Guid id, string name, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Put, $"/identity-document-types/{id}", new DocumentTypeRequest(name), cancellationToken);

    public async Task<ApiResult> DeleteDocumentTypeAsync(Guid id, CancellationToken cancellationToken) =>
        await SendAsync<object>(HttpMethod.Delete, $"/identity-document-types/{id}", null, cancellationToken);

    private async Task<string?> TokenAsync()
    {
        var context = accessor.HttpContext;

        return context is null
            ? null
            : await context.GetTokenAsync(CookieAuthenticationDefaults.AuthenticationScheme, SignInEndpoints.AccessTokenName);
    }

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        var token = await TokenAsync();
        if (string.IsNullOrEmpty(token))
        {
            return new ApiResult<T>(ApiStatus.SessionRejected);
        }

        try
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is HttpContent content)
            {
                request.Content = content;
            }
            else if (body is not null)
            {
                request.Content = JsonContent.Create(body, body.GetType());
            }

            using var response = await http.SendAsync(request, cancellationToken);

            return response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new ApiResult<T>(ApiStatus.SessionRejected),
                // Only this refusal means the password; any other one is a plain lack of permission.
                HttpStatusCode.Forbidden => new ApiResult<T>(
                    await ReadProblemTitleAsync(response, cancellationToken) == PasswordChangeProblem.Title
                        ? ApiStatus.PasswordChangePending
                        : ApiStatus.Forbidden),
                HttpStatusCode.NotFound => new ApiResult<T>(ApiStatus.NotFound, Problem: await ReadProblemAsync(response, cancellationToken)),
                HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.RequestEntityTooLarge => await ReadRejectionAsync<T>(response, cancellationToken),
                // A 502 with problem details is the API saying the mail did not leave; one without them is a proxy failing.
                HttpStatusCode.BadGateway when await ReadProblemTitleAsync(response, cancellationToken) is not null =>
                    new ApiResult<T>(ApiStatus.MailFailed),
                _ when response.IsSuccessStatusCode => await ReadSuccessAsync<T>(response, cancellationToken),
                _ => new ApiResult<T>(ApiStatus.Unavailable),
            };
        }
        catch (HttpRequestException)
        {
            return new ApiResult<T>(ApiStatus.Unavailable);
        }
        catch (JsonException)
        {
            return new ApiResult<T>(ApiStatus.Unavailable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The request timed out.
            return new ApiResult<T>(ApiStatus.Unavailable);
        }
    }

    // A call that should bring data and brings none, such as an answer a proxy emptied, is not a success.
    private static async Task<ApiResult<T>> ReadSuccessAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var value = await ReadValueAsync<T>(response, cancellationToken);

        return value is null && typeof(T) != typeof(object)
            ? new ApiResult<T>(ApiStatus.Unavailable)
            : new ApiResult<T>(ApiStatus.Success, value);
    }

    private static async Task<T?> ReadValueAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        response.Content.Headers.ContentLength is 0 || typeof(T) == typeof(object)
            ? default
            : await response.Content.ReadFromJsonAsync<T>(cancellationToken);

    // The API answers errors as problem details; the title and the detail are what a person needs.
    private static async Task<string?> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        Text(await ReadDetailsAsync(response, cancellationToken));

    // The body can be read only once, so the reason and the fields it names come out together.
    private static async Task<ApiResult<T>> ReadRejectionAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var problem = await ReadDetailsAsync(response, cancellationToken);

        return new ApiResult<T>(ApiStatus.Rejected, Problem: Text(problem)) { InvalidFields = problem?.Errors?.Keys.ToList() };
    }

    private static string? Text(Problem? problem)
    {
        var text = string.Join(' ', new[] { problem?.Title, problem?.Detail }.Where(part => !string.IsNullOrWhiteSpace(part)));

        return text.Length == 0 ? null : text;
    }

    private static async Task<Problem?> ReadDetailsAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<Problem>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<string?> ReadProblemTitleAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<Problem>(cancellationToken))?.Title;
        }
        catch (JsonException)
        {
            // A refusal with no problem details, such as the plain 403 of a role.
            return null;
        }
    }

    private sealed record Problem(string? Title, string? Detail, Dictionary<string, string[]>? Errors = null);
}
