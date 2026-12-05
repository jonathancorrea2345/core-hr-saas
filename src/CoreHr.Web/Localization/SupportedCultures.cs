using Microsoft.AspNetCore.Localization;

namespace CoreHr.Web.Localization;

internal static class SupportedCultures
{
    public static readonly string[] All = ["es", "en"];

    public static void MapCultureSwitch(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/culture", (string culture, string redirectUri, HttpContext context) =>
        {
            if (!All.Contains(culture) || !IsLocal(redirectUri))
            {
                return Results.BadRequest();
            }

            context.Response.Cookies.Append(
                CookieRequestCultureProvider.DefaultCookieName,
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
                new CookieOptions { MaxAge = TimeSpan.FromDays(365), IsEssential = true, HttpOnly = true });

            return Results.LocalRedirect(redirectUri);
        });

    // Rejects absolute and protocol-relative addresses, so the switch cannot redirect to another site.
    private static bool IsLocal(string uri) =>
        uri.StartsWith('/') && !uri.StartsWith("//", StringComparison.Ordinal) && !uri.StartsWith("/\\", StringComparison.Ordinal) &&
        !uri.Any(char.IsControl);
}
