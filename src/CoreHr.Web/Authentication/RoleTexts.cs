namespace CoreHr.Web.Authentication;

/// <summary>The text key of each role, so every page names a role the same way.</summary>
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
}
