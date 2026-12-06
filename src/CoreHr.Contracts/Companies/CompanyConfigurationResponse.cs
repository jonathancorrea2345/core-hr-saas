namespace CoreHr.Contracts.Companies;

/// <summary>The configuration of the company of the authenticated account. The identifier is read-only.</summary>
public sealed record CompanyConfigurationResponse(string Identifier, string Name, string TimeZone, string DefaultLanguage);
