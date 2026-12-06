namespace CoreHr.Web.Components.Pages;

/// <summary>What is typed in the configuration form. The identifier is not here: it cannot be edited.</summary>
public sealed class CompanyConfigurationForm
{
    public string? Name { get; set; }

    public string? TimeZone { get; set; }

    public string? DefaultLanguage { get; set; }
}
