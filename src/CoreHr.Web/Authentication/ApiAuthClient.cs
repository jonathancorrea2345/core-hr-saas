using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CoreHr.Contracts.Authentication;

namespace CoreHr.Web.Authentication;

internal enum SignInStatus
{
    SignedIn,
    Rejected,
    Unavailable,
}

/// <summary>The result of signing in against the API. The token and the account exist only when signed in.</summary>
internal sealed record SignInOutcome(
    SignInStatus Status,
    string? AccessToken = null,
    TimeSpan Lifetime = default,
    CurrentAccountResponse? Account = null);

internal sealed class ApiAuthClient(HttpClient http)
{
    public async Task<SignInOutcome> SignInAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        try
        {
            using var login = await http.PostAsJsonAsync("/auth/login", new LoginRequest(email, password), cancellationToken);
            if (login.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            {
                return new SignInOutcome(SignInStatus.Rejected);
            }

            if (!login.IsSuccessStatusCode)
            {
                return new SignInOutcome(SignInStatus.Unavailable);
            }

            var token = await login.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
            if (string.IsNullOrEmpty(token?.AccessToken) || token.ExpiresIn <= 0)
            {
                return new SignInOutcome(SignInStatus.Unavailable);
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            using var me = await http.SendAsync(request, cancellationToken);
            if (!me.IsSuccessStatusCode)
            {
                return new SignInOutcome(SignInStatus.Unavailable);
            }

            var account = await me.Content.ReadFromJsonAsync<CurrentAccountResponse>(cancellationToken);

            return account is null
                ? new SignInOutcome(SignInStatus.Unavailable)
                : new SignInOutcome(SignInStatus.SignedIn, token.AccessToken, TimeSpan.FromSeconds(token.ExpiresIn), account);
        }
        catch (HttpRequestException)
        {
            return new SignInOutcome(SignInStatus.Unavailable);
        }
        catch (JsonException)
        {
            return new SignInOutcome(SignInStatus.Unavailable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The request timed out.
            return new SignInOutcome(SignInStatus.Unavailable);
        }
    }

    private sealed record TokenResponse(string? AccessToken, int ExpiresIn);
}
