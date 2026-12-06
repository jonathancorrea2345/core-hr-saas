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

    /// <summary>Asks the API to mail a recovery link. It answers the same for every account, so there is nothing to report.</summary>
    public async Task<RecoveryOutcome> RequestRecoveryAsync(string email, CancellationToken cancellationToken = default) =>
        await SendRecoveryAsync(
            () => http.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(email), cancellationToken),
            HttpStatusCode.Accepted,
            cancellationToken);

    public async Task<RecoveryOutcome> ResetPasswordAsync(
        string email, string token, string newPassword, CancellationToken cancellationToken = default) =>
        await SendRecoveryAsync(
            () => http.PostAsJsonAsync("/auth/reset-password", new ResetPasswordRequest(email, token, newPassword), cancellationToken),
            HttpStatusCode.NoContent,
            cancellationToken);

    /// <summary>Defines the password of an invited account with the code of the mailed link. The API gives the same refusal for every bad link.</summary>
    public async Task<RecoveryOutcome> AcceptInvitationAsync(
        string email, string token, string newPassword, CancellationToken cancellationToken = default) =>
        await SendRecoveryAsync(
            () => http.PostAsJsonAsync("/auth/accept-invitation", new AcceptInvitationRequest(email, token, newPassword), cancellationToken),
            HttpStatusCode.NoContent,
            cancellationToken);

    private static async Task<RecoveryOutcome> SendRecoveryAsync(
        Func<Task<HttpResponseMessage>> send, HttpStatusCode success, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await send();
            if (response.StatusCode == success)
            {
                return new RecoveryOutcome(RecoveryStatus.Done);
            }

            if (response.StatusCode != HttpStatusCode.BadRequest)
            {
                return new RecoveryOutcome(RecoveryStatus.Unavailable);
            }

            var problem = await ReadProblemAsync(response, cancellationToken);

            return problem?.Title == PasswordRecoveryProblem.InvalidLinkTitle
                ? new RecoveryOutcome(RecoveryStatus.InvalidLink)
                : new RecoveryOutcome(RecoveryStatus.Rejected, problem?.Detail);
        }
        catch (HttpRequestException)
        {
            return new RecoveryOutcome(RecoveryStatus.Unavailable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The request timed out.
            return new RecoveryOutcome(RecoveryStatus.Unavailable);
        }
    }

    private static async Task<ProblemBody?> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ProblemBody>(cancellationToken);
        }
        catch (JsonException)
        {
            // Not problem details, such as a page from a proxy.
            return null;
        }
    }

    private sealed record ProblemBody(string? Title, string? Detail);

    private sealed record TokenResponse(string? AccessToken, int ExpiresIn);
}

internal enum RecoveryStatus
{
    Done,
    /// <summary>The API refused the request: a malformed email, or a password that breaks the rules.</summary>
    Rejected,
    InvalidLink,
    Unavailable,
}

/// <param name="Status">What happened.</param>
/// <param name="Reason">Why a password was rejected, as the API words it.</param>
internal sealed record RecoveryOutcome(RecoveryStatus Status, string? Reason = null);
