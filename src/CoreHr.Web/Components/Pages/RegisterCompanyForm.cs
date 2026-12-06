namespace CoreHr.Web.Components.Pages;

/// <summary>What is typed in the registration form. The API validates it; the page only carries it.</summary>
public sealed class RegisterCompanyForm
{
    public string? Identifier { get; set; }

    public string? Name { get; set; }

    public string? TimeZone { get; set; }

    public string? DefaultLanguage { get; set; }

    public string? AdminEmail { get; set; }

    public string? AdminPassword { get; set; }
}
