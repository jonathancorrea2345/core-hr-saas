namespace CoreHr.Contracts.Companies;

/// <summary>The new configuration. The language is "es" or "en"; the identifier cannot be changed.</summary>
public sealed record UpdateCompanyConfigurationRequest(string Name, string TimeZone, string DefaultLanguage);
