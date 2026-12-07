using Microsoft.Extensions.Localization;

namespace CoreHr.Web.Authentication;

/// <summary>The translated name of each role, so every page names a role the same way.</summary>
internal static class RoleTexts
{
    /// <summary>The text key of the role, or <c>null</c> when the role has no translated name.</summary>
    public static string? KeyOf(string? role) =>
        role switch
        {
            "PlatformAdmin" => "RolePlatformAdmin",
            "CompanyAdmin" => "RoleCompanyAdmin",
            "Hr" => "RoleHr",
            "Manager" => "RoleManager",
            "Employee" => "RoleEmployee",
            _ => null,
        };

    /// <summary>The translated name of the role. A role without one is shown as it comes.</summary>
    public static string Display(IStringLocalizer<Texts> texts, string? role) =>
        KeyOf(role) is { } key ? texts[key] : role ?? "";
}
