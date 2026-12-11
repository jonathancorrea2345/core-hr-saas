using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CoreHr.Contracts.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CoreHr.Web.Authentication;

internal static class SessionApiCalls
{
    /// <summary>
    /// What every call to the API has in common: the token of the session, the refusals of access and an API that does
    /// not answer. <paramref name="read"/> handles any other response.
    /// </summary>
    public static async Task<T> SendInSessionAsync<T>(
        this HttpClient http,
        IHttpContextAccessor accessor,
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
